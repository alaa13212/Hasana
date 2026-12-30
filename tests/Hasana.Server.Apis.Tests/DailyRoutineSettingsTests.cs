using Hasana.Application.DailyRoutines;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Teams;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Organisations;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>How a workspace admin sets up the Daily routine for the organisation.</summary>
public sealed class DailyRoutineSettingsTests(PostgresContainer postgres) : IAsyncLifetime
{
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
    public async Task Only_a_workspace_admin_changes_it()
    {
        IOrganisationSettingsService members = _workspace.Server.Api<IOrganisationSettingsService>(_mona.Browser);
        OrganisationSettingsForm form = (await members.GetAsync(Ct)).ToForm();
        form.IsDailyRoutineOn = true;

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => members.ChangeAsync(form, Ct));

        Assert.False((await Settings.GetAsync(Ct)).IsDailyRoutineOn);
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
