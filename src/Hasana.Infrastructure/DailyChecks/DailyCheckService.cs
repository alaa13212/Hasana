using Hasana.Application.DailyChecks;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyChecks;

internal sealed class DailyCheckService(
    HasanaDbContext db,
    ISlackClient client,
    ISlackDirectory directory,
    ISlackTokens tokens,
    ISlackFailures failures,
    ICurrentPerson currentPerson,
    IChangeList changes,
    IDailyCheckDays days,
    TimeProvider clock) : IDailyCheckService
{
    public async Task<DailyCheckSettings> GetAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await ReadSettingsAsync(cancellationToken);
    }

    public async Task<DailyCheckSettings> TurnAsync(bool isOn, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingSlackAsync(async () =>
        {
            SlackConnection connection = await db.SlackConnections.SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.SlackNotConnected);
            if (connection.HasDailyChecks == isOn)
                return;

            connection.HasDailyChecks = isOn;
            changes.Add(admin, OrganisationSettingChange.OfDailyChecks(isOn));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            await days.PassOverAsync(cancellationToken);
        });
        return await ReadSettingsAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<string>> FindMissingPermissionsAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        SlackConnection connection = await GetConnectionAsync(cancellationToken);
        SlackReply<SlackTokenAnswer> reply = await client.AskAboutTokenAsync(await OpenTokenAsync(connection, cancellationToken), cancellationToken);
        if (reply is not { Answer.IsOk: true, Permissions: { } granted })
            throw await RefusalOfAsync(connection, reply.Answer?.Error, cancellationToken);

        return SlackPermissions.FOR_DAILY_CHECKS.Except(granted).ToList();
    }

    public async Task<IReadOnlyList<SlackChannel>> GetChannelsAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        SlackConnection connection = await GetOnConnectionAsync(cancellationToken);
        SlackFinding<IReadOnlyList<FoundSlackChannel>> channels = await directory.ReadChannelsAsync(await OpenTokenAsync(connection, cancellationToken), cancellationToken);
        if (channels.Found is not { } found)
            throw await RefusalOfAsync(connection, channels.Error, cancellationToken);

        return found.Where(channel => channel is { Name: not null, IsArchived: false }).OrderBy(channel => channel.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(channel => new SlackChannel(channel.Id, channel.Name!, channel.HasApp)).ToList();
    }

    public async Task<IReadOnlyList<ChannelMember>> GetMembersAsync(long checkId, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        string channelId = await db.DailyChecks.Where(check => check.Id == checkId).Select(check => check.ChannelId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownDailyCheck);
        SlackConnection connection = await GetOnConnectionAsync(cancellationToken);
        SlackFinding<IReadOnlyList<SlackAccount>> people = await directory.ReadPeopleAsync(await OpenTokenAsync(connection, cancellationToken), channelId, cancellationToken);
        if (people.Found is not { } accounts)
            throw await RefusalOfAsync(connection, people.Error, cancellationToken);

        string[] accountIds = accounts.Select(account => account.Id).ToArray();
        Dictionary<string, string> linked = await db.SlackLinks.Where(link => accountIds.Contains(link.SlackUserId)).Select(link => new { link.SlackUserId, link.Person.Name })
            .ToDictionaryAsync(link => link.SlackUserId, link => link.Name, cancellationToken);
        return accounts.Select(account => new ChannelMember(account.Id, linked.GetValueOrDefault(account.Id, account.ShownName))).OrderBy(member => member.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<DailyCheckSettings> MakeAsync(NewDailyCheckForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        SlackConnection asked = await GetOnConnectionAsync(cancellationToken);
        SlackReply<SlackChannelAnswer> reply = await client.ReadChannelAsync(await OpenTokenAsync(asked, cancellationToken), form.ChannelId, cancellationToken);
        if (reply.Answer is not { IsOk: true })
            throw await RefusalOfAsync(asked, reply.Answer?.Error, cancellationToken);
        if (reply.Answer.Channel is not { Name: { } name, IsArchived: false } channel)
            throw new RefusedException(Refusal.UnknownSlackChannel);

        await db.ChangeHoldingSlackAsync(async () =>
        {
            SlackConnection connection = await GetOnConnectionAsync(cancellationToken);
            if (connection.WorkspaceId != asked.WorkspaceId)
                throw new RefusedException(Refusal.UnknownSlackChannel);
            if (await db.DailyChecks.AnyAsync(check => check.ChannelId == channel.Id, cancellationToken))
                throw new RefusedException(Refusal.DailyCheckChannelTaken);

            DailyCheck made = new() { ChannelId = channel.Id, ChannelName = name };
            made.Set(form.ToValues(), await ReadCalendarAsync(cancellationToken));
            db.DailyChecks.Add(made);
            changes.Add(admin, OrganisationSettingChange.OfDailyCheck(new RecordedDailyCheckChange(name, null, made.Values)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ReadSettingsAsync(cancellationToken);
    }

    public async Task<DailyCheckSettings> ChangeAsync(DailyCheckForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        IReadOnlyList<ChannelMember> found = await FindNewlyLeftOutAsync(form, cancellationToken);
        await db.ChangeHoldingSlackAsync(async () =>
        {
            DailyCheck check = await GetCheckAsync(form.Id, cancellationToken);
            WorkingCalendar calendar = await ReadCalendarAsync(cancellationToken);
            DailyCheckEdit edit = form.ToEdit().From(calendar.Today);
            DailyCheckValues before = check.Values.From(calendar.Today);
            if (edit.After.SkipDates.Any(date => date < calendar.Today))
                throw new RefusedException(Refusal.SkipDatePassed);
            if (edit.IsOvertakenBy(before))
                throw new RefusedException(Refusal.DailyCheckChangedMeanwhile);

            check.Set(edit.On(before).Naming([.. before.LeftOut, .. found]), calendar);
            IReadOnlyList<OrganisationSettingChange> entries = OrganisationSettingChange.OfDailyCheckEdit(check.ChannelName, new DailyCheckEdit(before, check.Values));
            if (entries.Count == 0)
                return;

            foreach (OrganisationSettingChange entry in entries)
                changes.Add(admin, entry);

            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ReadSettingsAsync(cancellationToken);
    }

    public async Task<DailyCheckSettings> DeleteAsync(long checkId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await db.ChangeHoldingSlackAsync(async () =>
        {
            DailyCheck check = await GetCheckAsync(checkId, cancellationToken);
            db.DailyChecks.Remove(check);
            changes.Add(admin, OrganisationSettingChange.OfDailyCheck(new RecordedDailyCheckChange(check.ChannelName, check.Values, null)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ReadSettingsAsync(cancellationToken);
    }

    private async Task<DailyCheckSettings> ReadSettingsAsync(CancellationToken cancellationToken)
    {
        bool isOn = await db.SlackConnections.AnyAsync(connection => connection.HasDailyChecks, cancellationToken);
        bool isSlackOn = await db.Organisations.AnyAsync(organisation => organisation.IsSlackOn, cancellationToken);
        List<DailyCheck> checks = await db.DailyChecks.AsNoTracking().OrderBy(check => check.ChannelName).ThenBy(check => check.Id).ToListAsync(cancellationToken);
        DateOnly today = (await ReadCalendarAsync(cancellationToken)).Today;
        return new DailyCheckSettings(isOn, isSlackOn, checks.Select(check => DailyCheckView.From(check, today)).ToList());
    }

    /// <summary>The members of the channel whom <paramref name="form" /> leaves out for the first time; refuses with <see cref="Refusal.UnknownChannelMember" /> anyone who is none.</summary>
    private async Task<IReadOnlyList<ChannelMember>> FindNewlyLeftOutAsync(DailyCheckForm form, CancellationToken cancellationToken)
    {
        IReadOnlyList<ChannelMember> added = form.ToEdit().NewlyLeftOut;
        if (added.Count == 0)
            return [];

        List<ChannelMember> found = (await GetMembersAsync(form.Id, cancellationToken)).Intersect(added).ToList();
        return found.Count == added.Count ? found : throw new RefusedException(Refusal.UnknownChannelMember);
    }

    /// <summary>The connection to Slack; refuses without one, and while Slack refuses it.</summary>
    private async Task<SlackConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        SlackConnection connection = await db.SlackConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.SlackNotConnected);
        return connection.Problem is null ? connection : throw new RefusedException(Refusal.SlackNotWorking);
    }

    /// <summary>As <see cref="GetConnectionAsync" />, refusing also while Daily checks are off.</summary>
    private async Task<SlackConnection> GetOnConnectionAsync(CancellationToken cancellationToken)
    {
        SlackConnection connection = await GetConnectionAsync(cancellationToken);
        return connection.HasDailyChecks ? connection : throw new RefusedException(Refusal.DailyChecksOff);
    }

    private async Task<DailyCheck> GetCheckAsync(long checkId, CancellationToken cancellationToken) =>
        await db.DailyChecks.SingleOrDefaultAsync(check => check.Id == checkId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownDailyCheck);

    private async Task<WorkingCalendar> ReadCalendarAsync(CancellationToken cancellationToken) => new(await db.CalendarSettings().SingleAsync(cancellationToken), clock);

    private async Task<string> OpenTokenAsync(SlackConnection connection, CancellationToken cancellationToken) =>
        await tokens.OpenAsync(connection, cancellationToken) ?? throw new RefusedException(Refusal.SlackNotWorking);

    /// <summary>What to refuse with when Slack refused with <paramref name="error" />, null when it gave no answer; stops everything when it refuses the token itself.</summary>
    private async Task<RefusedException> RefusalOfAsync(SlackConnection connection, string? error, CancellationToken cancellationToken)
    {
        if (error is null)
            return new RefusedException(Refusal.SlackUnreachable);
        if (SlackErrors.OF_PERMISSION.Contains(error))
            return new RefusedException(Refusal.SlackPermissionMissing);
        if (SlackErrors.OF_CHANNEL.Contains(error))
            return new RefusedException(Refusal.UnknownSlackChannel);
        if (SlackErrors.FindTokenProblem(error) is not { } problem)
            return new RefusedException(Refusal.SlackRequestRefused);

        await failures.StopAsync(connection, problem, cancellationToken);
        return new RefusedException(Refusal.SlackNotWorking);
    }
}
