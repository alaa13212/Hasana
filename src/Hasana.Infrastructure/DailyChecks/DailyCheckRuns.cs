using Hasana.Domain.Calendar;
using Hasana.Domain.DailyChecks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyChecks;

internal sealed class DailyCheckRuns(HasanaDbContext db, ISlackTokens tokens, ISlackClient client, ISlackDirectory directory, ISlackFailures failures, INoticeProducer notices, TimeProvider clock, ILogger<DailyCheckRuns> logger) : IDailyCheckRuns
{
    /// <summary>How long a check whose report is being made is kept from other processes, from its start or its last message.</summary>
    private static readonly TimeSpan LEASE = TimeSpan.FromMinutes(10);

    /// <summary>The time from one message in a channel to the next.</summary>
    private static readonly TimeSpan SPACING = TimeSpan.FromSeconds(1);

    public async Task<IReadOnlyList<long>> ReadDueAsync(CancellationToken cancellationToken)
    {
        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar || !calendar.IsWorkingDay(calendar.Today))
            return [];

        DateTimeOffset now = calendar.Now;
        return await Open(calendar).Where(check => (check.TakenUntil == null || check.TakenUntil <= now) && (check.NextTryAt == null || check.NextTryAt <= now))
            .OrderBy(check => check.Time).ThenBy(check => check.Id).Select(check => check.Id).ToListAsync(cancellationToken);
    }

    public async Task DropUnfinishedAsync(CancellationToken cancellationToken)
    {
        if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar || !await Unfinished(calendar).AnyAsync(cancellationToken))
            return;

        await db.ChangeHoldingSlackAsync(async () =>
        {
            foreach (DailyCheck check in await Unfinished(calendar).ToListAsync(cancellationToken))
                check.Settle(check.BegunOn!.Value, didFail: true);

            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task RunAsync(long checkId, CancellationToken cancellationToken)
    {
        if (await TakeAsync(checkId, cancellationToken) is not { } run || await tokens.OpenAsync(run.Connection, cancellationToken) is not { } token)
            return;

        SlackFinding<IReadOnlyList<SlackAccount>> people = await directory.ReadPeopleAsync(token, run.Check.ChannelId, cancellationToken);
        if (people.Found is not { } accounts)
        {
            await GiveUpAsync(run, (people.Error, people.Trouble), cancellationToken);
            return;
        }

        SlackFinding<IReadOnlySet<string>> posters = await directory.ReadPostersAsync(token, new SlackChannelSince(run.Check.ChannelId, run.DayStart), cancellationToken);
        if (posters.Found is not { } posterIds)
        {
            await GiveUpAsync(run, (posters.Error, posters.Trouble), cancellationToken);
            return;
        }

        DailyCheckReport report = new(run.Check.Language, run.Check.Reasons);
        IReadOnlyList<ReportedMember> members = await ReadMembersAsync(new ChannelPeople(ListedAmong(accounts, run.Check), posterIds), run.Day, cancellationToken);
        IReadOnlyList<DailyCheckReportPart> parts = report.Write(members, run.Check.ReportedAccounts);
        for (int index = 0; index < parts.Count; index++)
        {
            if (index > 0)
                await Task.Delay(SPACING, clock, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            if (!await PostAsync(run, new ReportMessage(token, new SlackPost(run.Check.ChannelId, report.Title, parts[index].Table) { Opening = parts[index].Opening }, parts[index].AccountIds)))
                return;
        }

        await ChangeAsync(run, check => check.Settle(run.Day, didFail: false), cancellationToken);
    }

    /// <summary>The end of a lease that starts at <paramref name="now" />, in whole milliseconds.</summary>
    private static DateTimeOffset LeaseFrom(DateTimeOffset now) => DateTimeOffset.FromUnixTimeMilliseconds((now + LEASE).ToUnixTimeMilliseconds());

    /// <summary>The people among <paramref name="accounts" /> whom <paramref name="check" /> does not skip by the status they have now.</summary>
    private IReadOnlyList<SlackAccount> ListedAmong(IReadOnlyList<SlackAccount> accounts, DailyCheck check)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return accounts.Where(account => !check.Skips(account.Id, account.StatusEmojiAt(now))).ToList();
    }

    /// <summary>The checks that today, which is none of their Skip dates, still brings a report of, their time having come, while Daily checks and Slack messages are on and nothing keeps messages from Slack.</summary>
    private IQueryable<DailyCheck> Open(WorkingCalendar calendar)
    {
        (DateTimeOffset now, DateOnly today, TimeOnly time) = (calendar.Now, calendar.Today, calendar.TimeOfDay);
        return db.DailyChecks.Where(check => check.Time <= time && (check.SettledOn == null || check.SettledOn < today) && check.PassedOverOn != today && !check.SkipDates.Contains(today)
                                             && db.Organisations.Any(organisation => organisation.IsSlackOn)
                                             && db.SlackConnections.Any(connection => connection.HasDailyChecks && connection.Problem == null && (connection.PausedUntil == null || connection.PausedUntil <= now)));
    }

    /// <summary>The checks that no process has and whose report was posted in part and gets no more: its day has ended, was passed over or became a Skip date, or Daily checks are off.</summary>
    private IQueryable<DailyCheck> Unfinished(WorkingCalendar calendar)
    {
        (DateTimeOffset now, DateOnly today) = (calendar.Now, calendar.Today);
        return db.DailyChecks.Where(check => check.ReportedAccounts.Length > 0 && (check.TakenUntil == null || check.TakenUntil <= now)
                                             && (check.BegunOn != today || check.PassedOverOn == today || check.SkipDates.Contains(today) || !db.SlackConnections.Any(connection => connection.HasDailyChecks)));
    }

    /// <summary>Keeps the check with <paramref name="checkId" /> from other processes; null when it is not due any more.</summary>
    private async Task<DailyCheckRun?> TakeAsync(long checkId, CancellationToken cancellationToken)
    {
        DailyCheckRun? run = null;
        await db.ChangeHoldingSlackAsync(async () =>
        {
            run = null;
            if (!(await ReadDueAsync(cancellationToken)).Contains(checkId) || await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar)
                return;

            DailyCheck check = await db.DailyChecks.SingleAsync(item => item.Id == checkId, cancellationToken);
            run = new DailyCheckRun(check, await db.SlackConnections.AsNoTracking().SingleAsync(cancellationToken), calendar.Today) { DayStart = calendar.StartOf(calendar.Today), TakenUntil = LeaseFrom(calendar.Now) };
            check.Take(run.Day, run.TakenUntil);
            await db.SaveChangesAsync(cancellationToken);
        });
        db.ChangeTracker.Clear();
        return run;
    }

    /// <summary>Sends <paramref name="message" /> and notes what came of it, both to their end even while Hasana shuts down; whether it arrived.</summary>
    private async Task<bool> PostAsync(DailyCheckRun run, ReportMessage message)
    {
        if (!await NoteSendingAsync(run, message.AccountIds, CancellationToken.None))
        {
            await ChangeAsync(run, check => check.TakenUntil = null, CancellationToken.None);
            return false;
        }

        SlackReply<SlackAnswer> reply = await client.PostAsync(message.Token, message.Post, CancellationToken.None);
        if (reply.Answer is { IsOk: true })
        {
            await ChangeAsync(run, check => check.NoteArrival(), CancellationToken.None);
            return true;
        }

        await ChangeAsync(run, check => check.NoteLoss(message.AccountIds), CancellationToken.None);
        await GiveUpAsync(run, (reply.Answer?.Error, reply.Trouble), CancellationToken.None);
        return false;
    }

    /// <summary>Notes that a message about <paramref name="accountIds" /> is on its way; false when it must not go out any more, as when the day has ended or an admin changed what the report needs.</summary>
    private async Task<bool> NoteSendingAsync(DailyCheckRun run, IReadOnlyList<string> accountIds, CancellationToken cancellationToken)
    {
        bool canGo = false;
        await db.ChangeHoldingSlackAsync(async () =>
        {
            canGo = false;
            if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar || calendar.Today != run.Day || !calendar.IsWorkingDay(run.Day)
                || await Open(calendar).SingleOrDefaultAsync(check => check.Id == run.Check.Id && check.TakenUntil == run.TakenUntil, cancellationToken) is not { } check
                || !await db.SlackConnections.AnyAsync(connection => connection.EncryptedToken == run.Connection.EncryptedToken, cancellationToken))
                return;

            DateTimeOffset until = LeaseFrom(calendar.Now);
            check.NoteSending(accountIds, until);
            await db.SaveChangesAsync(cancellationToken);
            run.TakenUntil = until;
            canGo = true;
        });
        return canGo;
    }

    /// <summary>Makes <paramref name="change" /> to the check of <paramref name="run" /> while the process still has it.</summary>
    private Task ChangeAsync(DailyCheckRun run, Action<DailyCheck> change, CancellationToken cancellationToken) => ChangeAsync(run, check =>
    {
        change(check);
        return Task.CompletedTask;
    }, cancellationToken);

    /// <summary>As <see cref="ChangeAsync(DailyCheckRun, Action{DailyCheck}, CancellationToken)" />, in one transaction with all that <paramref name="change" /> does.</summary>
    private Task ChangeAsync(DailyCheckRun run, Func<DailyCheck, Task> change, CancellationToken cancellationToken) => db.ChangeHoldingSlackAsync(async () =>
    {
        if (await db.DailyChecks.SingleOrDefaultAsync(check => check.Id == run.Check.Id && check.TakenUntil == run.TakenUntil, cancellationToken) is not { } check)
            return;

        await change(check);
        await db.SaveChangesAsync(cancellationToken);
    });

    /// <summary>Ends <paramref name="run" /> without its report: until later after trouble that passes, for the day after a refusal, of which it tells the workspace admins once until the check can run again, and with every other message to Slack when it refuses the token itself.</summary>
    private async Task GiveUpAsync(DailyCheckRun run, (string? Error, SendingTrouble? Trouble) reason, CancellationToken cancellationToken)
    {
        if (reason.Error is not { } error || reason.Trouble is not null)
        {
            await ChangeAsync(run, check => check.Postpone(clock.GetUtcNow(), reason.Trouble?.RetryAfter), cancellationToken);
            return;
        }

        if (SlackErrors.FindTokenProblem(error) is { } problem)
        {
            await ChangeAsync(run, check => check.Settle(run.Day, didFail: true), cancellationToken);
            logger.LogError("Slack messages stopped: Slack refuses the connection to Workspace={WorkspaceId} with Error={Error}.", run.Connection.WorkspaceId, error);
            await failures.StopAsync(run.Connection, problem, cancellationToken);
            return;
        }

        await ChangeAsync(run, async check =>
        {
            check.Settle(run.Day, didFail: true);
            check.Break(DailyCheckProblems.Of(error));
            if (check.IsProblemTold)
                return;

            await notices.ProduceDailyCheckBrokenAsync(check, cancellationToken);
            check.NoteTold();
        }, cancellationToken);
        logger.LogWarning("Slack refused the report of DailyCheckId={DailyCheckId} in ChannelId={ChannelId} with Error={Error}.", run.Check.Id, run.Check.ChannelId, error);
    }

    private async Task<IReadOnlyList<ReportedMember>> ReadMembersAsync(ChannelPeople channel, DateOnly today, CancellationToken cancellationToken)
    {
        IReadOnlyList<NamedAccount> named = await db.NameAccountsAsync(channel.Accounts, cancellationToken);
        long[] personIds = named.Select(account => account.PersonId).OfType<long>().ToArray();
        Dictionary<long, MemberFigures> figures = (await db.Tasks.Where(task => task.ClosedAt == null && personIds.Contains(task.AssigneeId!.Value))
            .SelectTested(db.IsLateOn(today), (task, isLate) => new { PersonId = task.AssigneeId!.Value, IsLate = isLate, IsFutureDue = task.DueDate >= today || db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id) })
            .GroupBy(task => task.PersonId)
            .Select(tasks => new { PersonId = tasks.Key, Total = tasks.Count(), Overdue = tasks.Count(task => task.IsLate), HasFutureDue = tasks.Any(task => task.IsFutureDue) })
            .ToListAsync(cancellationToken)).ToDictionary(person => person.PersonId, person => new MemberFigures(person.Total, person.Overdue, person.HasFutureDue));
        return named.Select(account => new ReportedMember(account.Id, account.Name, account.PersonId is { } personId ? figures.GetValueOrDefault(personId, MemberFigures.NONE) : null, channel.PosterIds.Contains(account.Id))).ToList();
    }

    /// <summary>The accounts of the people in a channel, and Slack's ids of the accounts that posted there that day.</summary>
    private sealed record ChannelPeople(IReadOnlyList<SlackAccount> Accounts, IReadOnlySet<string> PosterIds);

    /// <summary>A message of a report, sent with <paramref name="Token" />, and Slack's ids of the accounts in it.</summary>
    private sealed record ReportMessage(string Token, SlackPost Post, IReadOnlyList<string> AccountIds);
}
