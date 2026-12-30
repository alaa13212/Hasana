using Hasana.Domain.Calendar;
using Hasana.Domain.DailyChecks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyChecks;

internal sealed class DailyCheckRuns(HasanaDbContext db, ISlackTokens tokens, ISlackClient client, ISlackDirectory directory, ISlackFailures failures, TimeProvider clock, ILogger<DailyCheckRuns> logger) : IDailyCheckRuns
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

        DailyCheckReport report = new(run.Check.Language);
        IReadOnlyList<ReportedMember> members = await ReadMembersAsync(accounts, run.Day, cancellationToken);
        IReadOnlyList<DailyCheckReportPart> parts = report.Write(members.Where(member => !run.Check.ReportedAccounts.Contains(member.AccountId)));
        for (int index = 0; index < parts.Count; index++)
        {
            if (index > 0)
                await Task.Delay(SPACING, clock, cancellationToken);
            if (!await NoteSendingAsync(run, parts[index], cancellationToken))
            {
                await ChangeAsync(run, check => check.TakenUntil = null, cancellationToken);
                return;
            }

            SlackReply<SlackAnswer> reply = await client.PostAsync(token, new SlackPost(run.Check.ChannelId, report.Title, parts[index].Table), cancellationToken);
            if (reply.Answer is { IsOk: true })
                continue;

            await ChangeAsync(run, check => check.ReportedAccounts = check.ReportedAccounts.Except(parts[index].AccountIds).ToArray(), cancellationToken);
            await GiveUpAsync(run, (reply.Answer?.Error, reply.Trouble), cancellationToken);
            return;
        }

        await ChangeAsync(run, check => check.Settle(run.Day, didFail: false), cancellationToken);
    }

    /// <summary>The end of a lease that starts at <paramref name="now" />, in the whole milliseconds the database keeps as they are.</summary>
    private static DateTimeOffset LeaseFrom(DateTimeOffset now) => DateTimeOffset.FromUnixTimeMilliseconds((now + LEASE).ToUnixTimeMilliseconds());

    /// <summary>The checks that today still brings a report of, their time having come, while Daily checks and Slack messages are on and nothing keeps messages from Slack.</summary>
    private IQueryable<DailyCheck> Open(WorkingCalendar calendar)
    {
        (DateTimeOffset now, DateOnly today, TimeOnly time) = (calendar.Now, calendar.Today, calendar.TimeOfDay);
        return db.DailyChecks.Where(check => check.Time <= time && (check.SettledOn == null || check.SettledOn < today)
                                             && db.Organisations.Any(organisation => organisation.IsSlackOn)
                                             && db.SlackConnections.Any(connection => connection.HasDailyChecks && connection.Problem == null && (connection.PausedUntil == null || connection.PausedUntil <= now)));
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
            run = new DailyCheckRun(check, await db.SlackConnections.AsNoTracking().SingleAsync(cancellationToken), calendar.Today) { TakenUntil = LeaseFrom(calendar.Now) };
            check.Take(run.Day, run.TakenUntil);
            await db.SaveChangesAsync(cancellationToken);
        });
        db.ChangeTracker.Clear();
        return run;
    }

    /// <summary>Notes that <paramref name="part" /> is on its way; false when it must not go out any more, as when the day has ended or an admin changed what the report needs.</summary>
    private async Task<bool> NoteSendingAsync(DailyCheckRun run, DailyCheckReportPart part, CancellationToken cancellationToken)
    {
        bool canGo = false;
        await db.ChangeHoldingSlackAsync(async () =>
        {
            canGo = false;
            if (await db.FindCalendarAsync(clock, cancellationToken) is not { } calendar || calendar.Today != run.Day || !calendar.IsWorkingDay(run.Day)
                || await Open(calendar).SingleOrDefaultAsync(check => check.Id == run.Check.Id && check.TakenUntil == run.TakenUntil, cancellationToken) is not { } check
                || !await db.SlackConnections.AnyAsync(connection => connection.EncryptedToken == run.Connection.EncryptedToken, cancellationToken))
                return;

            check.ReportedAccounts = [.. check.ReportedAccounts, .. part.AccountIds];
            check.TakenUntil = LeaseFrom(calendar.Now);
            await db.SaveChangesAsync(cancellationToken);
            run.TakenUntil = check.TakenUntil.Value;
            canGo = true;
        });
        return canGo;
    }

    /// <summary>Makes <paramref name="change" /> to the check of <paramref name="run" /> while the process still has it.</summary>
    private Task ChangeAsync(DailyCheckRun run, Action<DailyCheck> change, CancellationToken cancellationToken) => db.ChangeHoldingSlackAsync(async () =>
    {
        if (await db.DailyChecks.SingleOrDefaultAsync(check => check.Id == run.Check.Id && check.TakenUntil == run.TakenUntil, cancellationToken) is not { } check)
            return;

        change(check);
        await db.SaveChangesAsync(cancellationToken);
    });

    /// <summary>Ends <paramref name="run" /> without its report: until later after trouble that passes, for the day after a refusal, and with every other message to Slack when it refuses the token itself.</summary>
    private async Task GiveUpAsync(DailyCheckRun run, (string? Error, SendingTrouble? Trouble) reason, CancellationToken cancellationToken)
    {
        if (reason.Error is not { } error || reason.Trouble is not null)
        {
            await ChangeAsync(run, check => check.Postpone(clock.GetUtcNow(), reason.Trouble?.RetryAfter), cancellationToken);
            return;
        }

        await ChangeAsync(run, check => check.Settle(run.Day, didFail: true), cancellationToken);
        if (SlackErrors.FindTokenProblem(error) is { } problem)
        {
            logger.LogError("Slack messages stopped: Slack refuses the connection to Workspace={WorkspaceId} with Error={Error}.", run.Connection.WorkspaceId, error);
            await failures.StopAsync(run.Connection, problem, cancellationToken);
            return;
        }

        logger.LogWarning("Slack refused the report of DailyCheckId={DailyCheckId} in ChannelId={ChannelId} with Error={Error}.", run.Check.Id, run.Check.ChannelId, error);
    }

    private async Task<IReadOnlyList<ReportedMember>> ReadMembersAsync(IReadOnlyList<SlackAccount> accounts, DateOnly today, CancellationToken cancellationToken)
    {
        string[] accountIds = accounts.Select(account => account.Id).ToArray();
        var linked = await db.SlackLinks.Where(link => accountIds.Contains(link.SlackUserId)).Select(link => new { link.SlackUserId, link.PersonId, link.Person.Name })
            .ToDictionaryAsync(link => link.SlackUserId, cancellationToken);
        long[] personIds = linked.Values.Select(link => link.PersonId).ToArray();
        Dictionary<long, MemberFigures> figures = (await db.Tasks.Where(task => task.ClosedAt == null && personIds.Contains(task.AssigneeId!.Value))
            .SelectTested(db.IsLateOn(today), (task, isLate) => new { PersonId = task.AssigneeId!.Value, IsLate = isLate, IsPlanned = task.DueDate >= today || db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id) })
            .GroupBy(task => task.PersonId)
            .Select(tasks => new { PersonId = tasks.Key, Total = tasks.Count(), Overdue = tasks.Count(task => task.IsLate), HasPlanned = tasks.Any(task => task.IsPlanned) })
            .ToListAsync(cancellationToken)).ToDictionary(person => person.PersonId, person => new MemberFigures(person.Total, person.Overdue, person.HasPlanned));
        return accounts.Select(account => linked.TryGetValue(account.Id, out var link)
            ? new ReportedMember(account.Id, link.Name, figures.GetValueOrDefault(link.PersonId, MemberFigures.NONE))
            : new ReportedMember(account.Id, account.ShownName, null)).ToList();
    }
}
