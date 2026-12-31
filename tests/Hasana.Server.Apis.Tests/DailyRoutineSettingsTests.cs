using System.Globalization;
using Hasana.Application.DailyRoutines;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Teams;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Organisations;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.DailyRoutines;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a workspace admin sets up the Daily routine for the organisation.</summary>
public sealed class DailyRoutineSettingsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _print;

    private IOrganisationSettingsService Settings => _workspace.Server.Api<IOrganisationSettingsService>(_workspace.Admin.Browser);

    private ITeamRemovalService Removals => _workspace.Server.Api<ITeamRemovalService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _print = await _workspace.CreateTeamAsync("Print");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task It_is_off_at_first_for_everyone_with_the_steps_that_are_quickly_done()
    {
        OrganisationSettings settings = await Settings.GetAsync(Ct);

        Assert.Equal((false, DailyRoutineAudience.Everyone), (settings.IsDailyRoutineOn, settings.DailyRoutineAudience));
        Assert.Equal([DailyRoutineStep.Inbox, DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate], settings.DailyRoutineSteps);
        Assert.Equal((new TimeOnly(13, 0), DailyRoutineReminder.HalfHour), (settings.DailyRoutineDeadline, settings.DailyRoutineReminder));
        Assert.Empty(settings.DailyRoutineSkipDates);
    }

    [Fact]
    public async Task Turning_it_on_who_has_it_and_its_steps_are_each_listed_with_the_teams_by_name()
    {
        await ChangeAsync(form =>
        {
            form.IsDailyRoutineOn = true;
            (form.DailyRoutineAudience, form.DailyRoutineTeamIds) = (DailyRoutineAudience.ChosenTeams, [_print, _art]);
            form.DailyRoutineSteps = [DailyRoutineStep.Answers, DailyRoutineStep.Inbox];
        });

        IReadOnlyList<SettingChange> changes = await Settings.GetChangesAsync(Ct);
        Assert.Equal(
            [
                (OrganisationSetting.DailyRoutine, (string[])["False"], (string[])["True"]),
                (OrganisationSetting.DailyRoutinePeople, ["Everyone"], ["ChosenTeams", "Art", "Print"]),
                (OrganisationSetting.DailyRoutineSteps, ["Inbox", "LateTasks", "PlannedWork", "TodaysUpdate"], ["Inbox", "Answers"]),
            ],
            changes.OrderBy(change => change.Setting).Select(change => (change.Setting, change.From.ToArray(), change.To.ToArray())));
    }

    [Fact]
    public async Task The_deadline_the_reminder_and_the_Skip_dates_are_each_listed()
    {
        await ChangeAsync(form => (form.DailyRoutineDeadline, form.DailyRoutineReminder, form.DailyRoutineSkipDates) = (new TimeOnly(14, 45), DailyRoutineReminder.None, [TODAY.AddDays(9), TODAY, TODAY]));

        OrganisationSettings settings = await Settings.GetAsync(Ct);
        Assert.Equal((new TimeOnly(14, 45), DailyRoutineReminder.None), (settings.DailyRoutineDeadline, settings.DailyRoutineReminder));
        Assert.Equal([TODAY, TODAY.AddDays(9)], settings.DailyRoutineSkipDates);
        Assert.Equal(
            [
                (OrganisationSetting.DailyRoutineDeadline, (string[])["13:00"], (string[])["14:45"]),
                (OrganisationSetting.DailyRoutineReminder, ["HalfHour"], ["None"]),
                (OrganisationSetting.DailyRoutineSkipDates, [], ["2026-12-08", "2026-12-17"]),
            ],
            (await Settings.GetChangesAsync(Ct)).OrderBy(change => change.Setting).Select(change => (change.Setting, change.From.ToArray(), change.To.ToArray())));
    }

    [Theory]
    [InlineData(8, "08:30", DailyRoutineReminder.HalfHour)]
    [InlineData(8, "08:29", DailyRoutineReminder.HalfHour)]
    [InlineData(8, "08:00", DailyRoutineReminder.None)]
    [InlineData(0, "00:15", DailyRoutineReminder.Hour)]
    [InlineData(12, "13:00", DailyRoutineReminder.Hour)]
    public async Task A_reminder_that_would_not_come_after_the_Reminder_hour_is_refused_while_the_routine_is_on(int reminderHour, string deadline, DailyRoutineReminder reminder)
    {
        void Change(OrganisationSettingsForm form) => (form.ReminderHour, form.DailyRoutineDeadline, form.DailyRoutineReminder) = (reminderHour, TimeOnly.Parse(deadline, CultureInfo.InvariantCulture), reminder);

        await AssertRefusedAsync(Refusal.DailyRoutineTimesTooEarly, Change);

        await ChangeAsync(Change);
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyRoutineTimesTooEarly, () => ChangeAsync(form => form.IsDailyRoutineOn = true));
    }

    [Fact]
    public async Task A_Reminder_hour_is_refused_that_leaves_the_reminder_no_time_after_it()
    {
        await ChangeAsync(form => form.IsDailyRoutineOn = true);
        await ChangeAsync(form => form.ReminderHour = 12);

        await TestWorkspace.AssertRefusedAsync(Refusal.DailyRoutineTimesTooEarly, () => ChangeAsync(form => form.ReminderHour = 13));

        Assert.Equal(12, (await Settings.GetAsync(Ct)).ReminderHour);
    }

    [Fact]
    public async Task One_admin_moving_the_Reminder_hour_while_another_moves_the_deadline_leaves_no_reminder_before_it()
    {
        await ChangeAsync(form => form.IsDailyRoutineOn = true);
        OrganisationSettingsForm hour = (await Settings.GetAsync(Ct)).ToForm();
        OrganisationSettingsForm deadline = (await Settings.GetAsync(Ct)).ToForm();
        hour.ReminderHour = 12;
        deadline.DailyRoutineDeadline = new TimeOnly(11, 0);

        await Settings.ChangeAsync(hour, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DailyRoutineTimesTooEarly, () => Settings.ChangeAsync(deadline, Ct));
    }

    [Fact]
    public async Task An_unknown_reminder_a_passed_Skip_date_and_too_many_are_refused()
    {
        await AssertRefusedAsync(Refusal.UnknownDailyRoutineReminder, form => form.DailyRoutineReminder = (DailyRoutineReminder)7);
        await AssertRefusedAsync(Refusal.SkipDatePassed, form => form.DailyRoutineSkipDates = [TODAY.AddDays(-1), TODAY]);
        await AssertRefusedAsync(Refusal.TooManySkipDates, form => form.DailyRoutineSkipDates = Enumerable.Range(0, 367).Select(TODAY.AddDays).ToList());

        Assert.Empty((await Settings.GetAsync(Ct)).DailyRoutineSkipDates);
    }

    [Fact]
    public async Task A_Skip_date_is_gone_once_it_passed_though_a_form_opened_before_still_has_it()
    {
        await ChangeAsync(form => form.DailyRoutineSkipDates = [TODAY, TODAY.AddDays(2)]);
        OrganisationSettingsForm opened = (await Settings.GetAsync(Ct)).ToForm();

        _workspace.Server.Clock.Advance(TimeSpan.FromHours(12));
        Assert.Equal([TODAY.AddDays(2)], (await Settings.GetAsync(Ct)).DailyRoutineSkipDates);
        opened.MemberCapacity = 9;
        await Settings.ChangeAsync(opened, Ct);

        Assert.Equal([TODAY.AddDays(2)], (await Settings.GetAsync(Ct)).DailyRoutineSkipDates);
        Assert.Equal([OrganisationSetting.MemberCapacity, OrganisationSetting.DailyRoutineSkipDates], (await Settings.GetChangesAsync(Ct)).Select(change => change.Setting));
    }

    [Fact]
    public async Task Passed_Skip_dates_are_not_kept()
    {
        await ChangeAsync(form => form.DailyRoutineSkipDates = [TODAY, TODAY.AddDays(2)]);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(12));

        await _workspace.Server.RunCheckAsync<OldDailyRoutineWorker>();

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal([TODAY.AddDays(2)], (await db.Organisations.AsNoTracking().SingleAsync(Ct)).DailyRoutineSkipDates);
    }

    [Fact]
    public async Task Only_a_workspace_admin_changes_it()
    {
        IOrganisationSettingsService members = _workspace.Server.Api<IOrganisationSettingsService>(_mona.Browser);
        OrganisationSettingsForm form = (await members.GetAsync(Ct)).ToForm();
        (form.IsDailyRoutineOn, form.DailyRoutineDeadline, form.DailyRoutineSkipDates) = (true, new TimeOnly(15, 0), [TODAY]);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => members.ChangeAsync(form, Ct));

        OrganisationSettings settings = await Settings.GetAsync(Ct);
        Assert.Equal((false, new TimeOnly(13, 0), 0), (settings.IsDailyRoutineOn, settings.DailyRoutineDeadline, settings.DailyRoutineSkipDates.Count));
    }

    [Fact]
    public async Task On_it_needs_a_step_and_for_chosen_teams_a_team_that_is_in_use()
    {
        await Removals.RetireAsync(_print, Ct);

        await AssertRefusedAsync(Refusal.DailyRoutineWithoutStep, form => form.DailyRoutineSteps = []);
        await AssertRefusedAsync(Refusal.UnknownDailyRoutineStep, form => form.DailyRoutineSteps = [(DailyRoutineStep)99]);
        await AssertRefusedAsync(Refusal.UnknownDailyRoutineAudience, form => form.DailyRoutineAudience = (DailyRoutineAudience)99);
        await AssertRefusedAsync(Refusal.DailyRoutineWithoutTeam, form => form.DailyRoutineAudience = DailyRoutineAudience.ChosenTeams);
        await AssertRefusedAsync(Refusal.TeamRetired, form => (form.DailyRoutineAudience, form.DailyRoutineTeamIds) = (DailyRoutineAudience.ChosenTeams, [_art, _print]));
        await AssertRefusedAsync(Refusal.UnknownTeam, form => (form.DailyRoutineAudience, form.DailyRoutineTeamIds) = (DailyRoutineAudience.ChosenTeams, [TestWorkspace.UNKNOWN_ID]));

        Assert.False((await Settings.GetAsync(Ct)).IsDailyRoutineOn);
    }

    [Fact]
    public async Task Off_it_may_have_no_step_but_cannot_be_turned_on_so()
    {
        await ChangeAsync(form => form.DailyRoutineSteps = []);

        await AssertRefusedAsync(Refusal.DailyRoutineWithoutStep, _ => { });
    }

    [Theory]
    [InlineData(TeamRemoval.Retire)]
    [InlineData(TeamRemoval.Delete)]
    public async Task Once_the_last_chosen_team_is_gone_nobody_has_it_and_other_settings_can_still_be_saved(TeamRemoval removal)
    {
        await TurnOnForAsync(_print);
        await SetMemberOfPrintAsync();
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync());

        await (removal == TeamRemoval.Retire ? Removals.RetireAsync(_print, Ct) : Removals.DeleteAsync(_print, Ct));

        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync());
        await ChangeAsync(form => form.MemberCapacity = 9);
        await TestWorkspace.AssertRefusedAsync(Refusal.DailyRoutineWithoutTeam, () => ChangeAsync(form => form.DailyRoutineSteps = [DailyRoutineStep.Inbox]));
        await TurnOnForAsync(_print, _art);
        Assert.Equal(["ChosenTeams", "Print"], (await Settings.GetChangesAsync(Ct))[0].From);
        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync());
    }

    [Fact]
    public async Task A_team_brought_back_has_it_again()
    {
        await TurnOnForAsync(_art);
        await Removals.RetireAsync(_art, Ct);
        Assert.Equal(DailyRoutinePhase.None, await PhaseAsync());

        await Removals.BringBackAsync(_art, Ct);

        Assert.Equal(DailyRoutinePhase.Open, await PhaseAsync());
    }

    [Fact]
    public async Task Two_admins_keep_each_others_changes_unless_they_change_the_same_setting()
    {
        OrganisationSettingsForm first = (await Settings.GetAsync(Ct)).ToForm();
        OrganisationSettingsForm second = (await Settings.GetAsync(Ct)).ToForm();
        OrganisationSettingsForm third = (await Settings.GetAsync(Ct)).ToForm();
        first.IsDailyRoutineOn = true;
        second.DailyRoutineSteps = [DailyRoutineStep.Inbox];
        third.DailyRoutineSteps = [DailyRoutineStep.LateTasks];

        await Settings.ChangeAsync(first, Ct);
        await Settings.ChangeAsync(second, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.OrganisationSettingChangedMeanwhile, () => Settings.ChangeAsync(third, Ct));

        OrganisationSettings settings = await Settings.GetAsync(Ct);
        Assert.True(settings.IsDailyRoutineOn);
        Assert.Equal([DailyRoutineStep.Inbox], settings.DailyRoutineSteps);
    }

    [Fact]
    public async Task One_admin_turning_it_on_while_another_takes_its_steps_leaves_no_routine_without_a_step()
    {
        OrganisationSettingsForm on = (await Settings.GetAsync(Ct)).ToForm();
        OrganisationSettingsForm withoutSteps = (await Settings.GetAsync(Ct)).ToForm();
        on.IsDailyRoutineOn = true;
        withoutSteps.DailyRoutineSteps = [];

        await Settings.ChangeAsync(on, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DailyRoutineWithoutStep, () => Settings.ChangeAsync(withoutSteps, Ct));
    }

    private async Task<DailyRoutinePhase> PhaseAsync() => (await _workspace.Server.Api<IDailyRoutineService>(_mona.Browser).GetAsync(Ct)).Phase;

    private Task SetMemberOfPrintAsync() => _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _print, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);

    private Task TurnOnForAsync(params long[] teamIds) =>
        ChangeAsync(form => (form.IsDailyRoutineOn, form.DailyRoutineAudience, form.DailyRoutineTeamIds) = (true, DailyRoutineAudience.ChosenTeams, teamIds));

    /// <summary>Fails unless turning the routine on with <paramref name="change" /> is refused with <paramref name="expected" />.</summary>
    private Task AssertRefusedAsync(Refusal expected, Action<OrganisationSettingsForm> change) => TestWorkspace.AssertRefusedAsync(expected, () => ChangeAsync(form =>
    {
        form.IsDailyRoutineOn = true;
        change(form);
    }));

    private async Task ChangeAsync(Action<OrganisationSettingsForm> change)
    {
        OrganisationSettingsForm form = (await Settings.GetAsync(Ct)).ToForm();
        change(form);
        await Settings.ChangeAsync(form, Ct);
    }
}
