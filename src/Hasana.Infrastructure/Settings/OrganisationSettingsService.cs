using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Settings;

internal sealed class OrganisationSettingsService(
    HasanaDbContext db,
    ICurrentPerson currentPerson,
    UploadCeiling ceiling,
    TimeProvider clock) : IOrganisationSettingsService
{
    private static readonly OrganisationSetting[] ROUTINE_SETTINGS = [OrganisationSetting.DailyRoutine, OrganisationSetting.DailyRoutinePeople, OrganisationSetting.DailyRoutineSteps];

    private static readonly OrganisationSetting[] ROUTINE_TIME_SETTINGS = [OrganisationSetting.DailyRoutine, OrganisationSetting.DailyRoutineDeadline, OrganisationSetting.DailyRoutineReminder, OrganisationSetting.ReminderHour];

    public async Task<OrganisationSettings> GetAsync(CancellationToken cancellationToken)
    {
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        organisation.DropPassedSkipDates(CalendarOf(organisation).Today);
        return OrganisationSettings.From(organisation, ceiling.Megabytes);
    }

    public async Task ChangeAsync(OrganisationSettingsForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        if (form.AttachmentSizeLimitMegabytes > ceiling.Megabytes)
            throw new RefusedException(Refusal.InvalidAttachmentSizeLimit);

        await db.ChangeHoldingOrganisationAsync(async () =>
        {
            Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
            WorkingCalendar calendar = CalendarOf(organisation);
            organisation.DropPassedSkipDates(calendar.Today);
            OrganisationSettingsEdit edit = form.ToEdit().From(calendar.Today);
            if (edit.After.DailyRoutineSkipDates.Any(date => date < calendar.Today))
                throw new RefusedException(Refusal.SkipDatePassed);

            if (edit.IsOvertakenBy(OrganisationSettingValues.Of(organisation, ceiling.Megabytes)))
                throw new RefusedException(Refusal.OrganisationSettingChangedMeanwhile);

            if (edit.Changed.Any(part => part.Setting == OrganisationSetting.DailyRoutinePeople))
                await db.RequireTeamsInUseAsync(edit.After.DailyRoutineTeamIds.Except(organisation.DailyRoutineTeamIds), cancellationToken);

            DailyRoutineReminderTime? reminderBefore = organisation.FindReminderToday(calendar);
            Dictionary<long, string> teamNames = await ReadTeamNamesAsync(organisation.DailyRoutineTeamIds.Union(edit.After.DailyRoutineTeamIds).ToList(), cancellationToken);
            IReadOnlyList<OrganisationSettingChange> changes = organisation.Apply(edit, new OrganisationSettingsReadout(ceiling.Megabytes, teamNames));
            if (organisation.IsAuthenticatorCodeRequired && changes.Any(change => change.Setting == OrganisationSetting.AuthenticatorCodeRequirement))
                await RequireOwnAuthenticatorCodeAsync(admin.Id, cancellationToken);

            if (changes.Any(change => ROUTINE_SETTINGS.Contains(change.Setting)))
                await RequireRoutineAsync(organisation, cancellationToken);
            if (organisation.IsDailyRoutineOn && !organisation.DailyRoutineTimes.IsPossible && changes.Any(change => ROUTINE_TIME_SETTINGS.Contains(change.Setting)))
                throw new RefusedException(Refusal.DailyRoutineTimesTooEarly);

            PassOverReminder(organisation, reminderBefore);

            changes.RecordAuthor(admin, clock.GetUtcNow());
            db.OrganisationSettingChanges.AddRange(changes);

            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            if (changes.Any(change => change.Setting == OrganisationSetting.GoalYearStart))
                await db.Goals.Where(goal => goal.ClosingUpdateId == null).ExecuteUpdateAsync(set => set.SetProperty(goal => goal.RemindersSetAt, clock.GetUtcNow()), cancellationToken);

            if (changes.Any(change => change.Setting == OrganisationSetting.DailyRoutineSteps))
                await db.DailyRoutineDays.Where(day => day.Outcome == DailyRoutineOutcome.NothingLeft).ExecuteDeleteAsync(cancellationToken);

            if (!organisation.IsPushOn)
                await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Push, cancellationToken);
            if (!organisation.IsSlackOn)
                await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Slack, cancellationToken);
        });
    }

    public async Task<int> CountFormsOpenToAnyoneAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await db.Forms.CountAsync(form => form.Audience == FormAudience.Anyone && form.Project.CompletedAt == null && !form.Project.IsArchived, cancellationToken);
    }

    public async Task<MissingAuthenticatorCodes> GetMissingAuthenticatorCodesAsync(CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        SignInProvider? provider = await db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        int heldBack = SignInProvider.IsPasswordSignInOn(provider)
            ? await db.People.Where(Person.IS_WITHOUT_AUTHENTICATOR_CODE).CountAsync(person => person.DeactivatedAt == null, cancellationToken)
            : 0;
        return MissingAuthenticatorCodes.From(admin, heldBack);
    }

    public async Task<IReadOnlyList<SettingChange>> GetChangesAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await db.OrganisationSettingChanges
            .OrderByDescending(change => change.ChangedAt)
            .ThenByDescending(change => change.Id)
            .Select(SettingChange.FROM_CHANGE)
            .ToListAsync(cancellationToken);
    }

    private WorkingCalendar CalendarOf(Organisation organisation) => new(new CalendarSettings(organisation.WorkWeek, organisation.TimeZone), clock);

    /// <summary>Leaves today without a reminder of the Daily routine when <paramref name="organisation" /> now has it at another time than <paramref name="before" />, null for none, and that has passed.</summary>
    private void PassOverReminder(Organisation organisation, DailyRoutineReminderTime? before)
    {
        WorkingCalendar calendar = CalendarOf(organisation);
        if (organisation.FindReminderToday(calendar) is { } reminder && reminder != before && reminder.Time <= calendar.TimeOfDay)
            organisation.DailyRoutineRemindedOn = reminder.Day;
    }

    /// <summary>Refuses a Daily routine that <paramref name="organisation" /> has on without a step, or for chosen teams of which none takes work.</summary>
    private async Task RequireRoutineAsync(Organisation organisation, CancellationToken cancellationToken)
    {
        if (!organisation.IsDailyRoutineOn)
            return;

        if (organisation.DailyRoutineSteps.Length == 0)
            throw new RefusedException(Refusal.DailyRoutineWithoutStep);

        if (organisation.DailyRoutineAudience == DailyRoutineAudience.ChosenTeams && !await db.Teams.AnyAsync(team => team.RetiredAt == null && organisation.DailyRoutineTeamIds.Contains(team.Id), cancellationToken))
            throw new RefusedException(Refusal.DailyRoutineWithoutTeam);
    }

    /// <summary>The names of the teams with <paramref name="teamIds" />, deleted ones included, by their ids.</summary>
    private Task<Dictionary<long, string>> ReadTeamNamesAsync(IReadOnlyList<long> teamIds, CancellationToken cancellationToken) =>
        db.Teams.Select(team => new { team.Id, team.Name }).Concat(db.GoneTeams.Select(team => new { team.Id, team.Name }))
            .Where(team => teamIds.Contains(team.Id))
            .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);

    /// <summary>Holds the workspace admin with <paramref name="adminId" /> until the open transaction ends, and refuses when they have a password account without an authenticator code.</summary>
    private async Task RequireOwnAuthenticatorCodeAsync(long adminId, CancellationToken cancellationToken)
    {
        await db.HoldPersonSharedAsync(adminId, cancellationToken);
        if (await db.People.Where(Person.IS_WITHOUT_AUTHENTICATOR_CODE).AnyAsync(person => person.Id == adminId, cancellationToken))
            throw new RefusedException(Refusal.OwnAuthenticatorCodeMissing);
    }
}
