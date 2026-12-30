using System.Net;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Application.TeamSources;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class TeamSourceTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly ProviderAccount HUDA = new("huda-at-provider", "huda@alnoor.example", Name: "Huda Al-Harbi", Groups: ["directory-admins"]);
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani", Groups: ["art-staff"]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HasanaSession _server = null!;
    private ITeamSourceService _source = null!;
    private ITeamService _teams = null!;
    private IPersonService _people = null!;
    private IOrganisationSettingsService _settings = null!;
    private long _art;
    private long _engineering;

    public async ValueTask InitializeAsync()
    {
        _server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(_server);
        await SignInProviderTests.ConnectAsync(_server, admin);
        await _server.SignInThroughProviderAsync(admin, HUDA);
        _source = _server.Api<ITeamSourceService>(admin);
        _teams = _server.Api<ITeamService>(admin);
        _people = _server.Api<IPersonService>(admin);
        _settings = _server.Api<IOrganisationSettingsService>(admin);
        _art = await _teams.CreateTeamAsync(new NewTeamForm { Name = "Art" }, Ct);
        _engineering = await _teams.CreateTeamAsync(new NewTeamForm { Name = "Engineering" }, Ct);
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task A_new_workspace_takes_its_teams_from_Hasana_with_nothing_mapped()
    {
        TeamSourceSettings settings = await _source.GetAsync(Ct);

        Assert.Equal(TeamSource.Hasana, settings.Source);
        Assert.True(settings.IsProviderConnected);
        Assert.Empty(settings.Mappings);
        Assert.Equal(TeamSource.Hasana, (await _teams.GetTeamsAsync(Ct)).Source);
    }

    [Fact]
    public async Task Group_mappings_set_team_roles_at_each_sign_in()
    {
        await SwitchToGroupsAsync(Map("art-leads", (_art, TeamRole.Lead)), Map("art-staff", (_art, TeamRole.Member)), Map("engineers", (_engineering, TeamRole.Guest)));

        SignedInPerson? sara = await _server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Groups = ["art-staff", "engineers"] });

        Assert.False(sara?.IsWorkspaceAdmin);
        Assert.Equal([("Sara Al-Qahtani", TeamRole.Member)], await MembersAsync(_art));
        Assert.Equal([("Sara Al-Qahtani", TeamRole.Guest)], await MembersAsync(_engineering));
    }

    [Fact]
    public async Task Two_roles_from_groups_in_one_team_resolve_to_the_strongest()
    {
        await SwitchToGroupsAsync(Map("art-leads", (_art, TeamRole.Lead)), Map("art-staff", (_art, TeamRole.Member)), Map("art-guests", (_art, TeamRole.Guest)));

        await _server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Groups = ["art-guests", "art-staff", "art-leads"] });

        Assert.Equal([("Sara Al-Qahtani", TeamRole.Lead)], await MembersAsync(_art));
    }

    [Fact]
    public async Task A_group_mapped_to_workspace_admin_makes_its_members_admins_and_leaving_it_ends_that()
    {
        await SwitchToGroupsAsync(Map("art-staff", (_art, TeamRole.Member)));
        CookieContainer sara = new();

        SignedInPerson? admin = await _server.SignInThroughProviderAsync(sara, SARA with { Groups = ["art-staff", "directory-admins"] });
        SignedInPerson? former = await _server.SignInThroughProviderAsync(sara, SARA);

        Assert.True(admin?.IsWorkspaceAdmin);
        Assert.False(former?.IsWorkspaceAdmin);
    }

    [Fact]
    public async Task An_Organisation_goals_owner_who_stops_being_workspace_admin_is_cleared()
    {
        await SwitchToGroupsAsync();
        CookieContainer sara = new();
        SignedInPerson? admin = await _server.SignInThroughProviderAsync(sara, SARA with { Groups = ["directory-admins"] });
        IGoalService goals = _server.Api<IGoalService>(sara);
        long goal = await goals.CreateGoalAsync(new NewGoalForm { Name = "Enter Egypt", Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) }, Ct);
        Assert.Equal(admin?.Id, (await goals.GetGoalAsync(goal, Ct)).Owner?.Id);

        await _server.SignInThroughProviderAsync(sara, SARA);

        GoalDetail detail = await goals.GetGoalAsync(goal, Ct);
        Assert.Null(detail.Owner);
        Assert.Equal((GoalActivityKind.OwnerChanged, ActorKind.Hasana, admin?.Id), (detail.LatestActivity[0].Kind, detail.LatestActivity[0].Actor.Kind, detail.LatestActivity[0].FromOwner?.Id));
    }

    [Fact]
    public async Task Someone_who_stops_being_workspace_admin_loses_their_standing_entries_in_a_project_they_read_only_as_one()
    {
        await SwitchToGroupsAsync(Map("art-leads", (_art, TeamRole.Lead)));
        CookieContainer lead = new();
        await _server.SignInThroughProviderAsync(lead, new ProviderAccount("omar-at-provider", "omar@alnoor.example", Name: "Omar Haddad", Groups: ["art-leads"]));
        CookieContainer sara = new();
        long former = (await _server.SignInThroughProviderAsync(sara, SARA with { Groups = ["directory-admins"] }))!.Id;
        IProjectService projects = _server.Api<IProjectService>(lead);
        ITaskTemplateService templates = _server.Api<ITaskTemplateService>(lead);
        long project = await projects.CreateProjectAsync(new NewProjectForm { Name = "Spring release", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
        await projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = project, RequiredReviewerIds = [former] }, Ct);
        TaskTemplateForm form = TaskTemplateForm.From(await templates.GetTemplateAsync(await templates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = project, Name = "Launch" }, Ct), Ct));
        form.Tasks[0].FollowerIds = [former];
        await templates.ChangeTemplateAsync(form, Ct);

        await _server.SignInThroughProviderAsync(sara, SARA);

        await using HasanaDbContext db = _server.OpenDatabase();
        Assert.False(await db.ProjectRequiredReviewers.AnyAsync(rule => rule.PersonId == former, Ct));
        Assert.False(await db.TemplateTaskFollowers.AnyAsync(follower => follower.PersonId == former, Ct));
    }

    [Fact]
    public async Task Movers_and_leavers_follow_the_directory_at_their_next_sign_in()
    {
        await SwitchToGroupsAsync(Map("art-staff", (_art, TeamRole.Member)), Map("engineers", (_engineering, TeamRole.Member)));
        CookieContainer sara = new();
        await _server.SignInThroughProviderAsync(sara, SARA);

        await _server.SignInThroughProviderAsync(sara, SARA with { Groups = ["engineers"] });
        Assert.Empty(await MembersAsync(_art));
        Assert.Equal([("Sara Al-Qahtani", TeamRole.Member)], await MembersAsync(_engineering));

        await _server.SignInThroughProviderAsync(sara, SARA with { Groups = [] });
        Assert.Empty(await MembersAsync(_engineering));
    }

    [Fact]
    public async Task Sign_in_is_refused_when_the_token_leaves_groups_out_and_nobody_is_signed_in_or_added()
    {
        await SwitchToGroupsAsync(Map("art-staff", (_art, TeamRole.Member)));
        CookieContainer browser = new();

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => _server.SignInThroughProviderAsync(browser, SARA with { Groups = null }));

        Assert.Equal(Refusal.ProviderGroupsMissing, refusal.Reason);
        Assert.Null((await _server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person);
        await using HasanaDbContext db = _server.OpenDatabase();
        Assert.False(await db.People.AnyAsync(person => person.Email == SARA.Email, Ct));
    }

    [Fact]
    public async Task Groups_left_out_matter_only_while_the_team_source_is_the_providers_groups()
    {
        SignedInPerson? sara = await _server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Groups = null });

        Assert.Equal("Sara Al-Qahtani", sara?.Name);
    }

    [Fact]
    public async Task Groups_seen_at_recent_sign_ins_and_not_yet_mapped_are_offered_and_memberless_teams_are_shown()
    {
        await _server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Groups = ["art-staff", "interns", "engineers"] });
        await _source.MapGroupAsync(Map("art-staff", (_art, TeamRole.Member)), Ct);

        TeamSourceSettings settings = await _source.GetAsync(Ct);

        Assert.Equal(["directory-admins", "engineers", "interns"], settings.UnmappedGroups);
        Assert.Equal(["Art", "Engineering"], settings.MemberlessTeams.Select(team => team.Name));
        long sara = await PersonIdAsync(SARA.Email);
        await _teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = sara, Role = TeamRole.Member }, Ct);
        Assert.Equal(["Engineering"], (await _source.GetAsync(Ct)).MemberlessTeams.Select(team => team.Name));
        await _people.DeactivateAsync(sara, Ct);
        Assert.Equal(["Art", "Engineering"], (await _source.GetAsync(Ct)).MemberlessTeams.Select(team => team.Name));

        _server.Clock.Advance(TimeSpan.FromDays(20));
        Assert.NotEmpty((await _source.GetAsync(Ct)).UnmappedGroups);
        _server.Clock.Advance(TimeSpan.FromDays(20));
        Assert.Empty((await _source.GetAsync(Ct)).UnmappedGroups);
    }

    [Fact]
    public async Task A_sync_that_takes_someone_out_of_a_team_tells_its_lead_once_however_often_and_together_it_runs()
    {
        await SwitchToGroupsAsync(Map("art-staff", (_art, TeamRole.Member)), Map("art-leads", (_art, TeamRole.Lead)), Map("art-guests", (_art, TeamRole.Guest)));
        CookieContainer lead = new();
        await _server.SignInThroughProviderAsync(lead, new ProviderAccount("lina-at-provider", "lina@alnoor.example", Name: "Lina Haddad", Groups: ["art-leads"]));
        await _server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        long sara = await PersonIdAsync(SARA.Email);
        long project = await _server.Api<IProjectService>(lead).CreateProjectAsync(new NewProjectForm { Name = "Posters", TeamId = _art }, Ct);
        ITaskService tasks = _server.Api<ITaskService>(lead);
        long task = await tasks.QuickAddAsync(new QuickAddForm { ProjectId = project, Name = "Draw the poster" }, Ct);
        await tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = sara }, Ct);
        IInboxService inbox = _server.Api<IInboxService>(lead);

        await _server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Groups = ["art-guests"] });
        Assert.Empty(await inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct));

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => _server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Groups = [] })));
        await _server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Groups = [] });

        InboxItemView item = Assert.Single(await inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct));
        Assert.Equal((NoticeKind.LeftTeam, "Sara Al-Qahtani"), (item.Kind, item.Actor.Name));
        Assert.True((await tasks.GetTaskAsync(task, Ct)).IsToReassign);

        await _server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        Assert.False((await tasks.GetTaskAsync(task, Ct)).IsToReassign);
    }

    [Fact]
    public async Task Memberships_follow_the_provider_so_Hasana_will_not_edit_them()
    {
        await SwitchToGroupsAsync(Map("art-staff", (_art, TeamRole.Member)));
        long sara = await SignInSaraAsync();

        MembershipForm form = new() { TeamId = _engineering, PersonId = sara, Role = TeamRole.Lead };
        Assert.Equal(Refusal.MembershipsFollowProvider, (await Assert.ThrowsAsync<RefusedException>(() => _teams.SetMemberAsync(form, Ct))).Reason);
        Assert.Equal(Refusal.MembershipsFollowProvider, (await Assert.ThrowsAsync<RefusedException>(() => _teams.RemoveMemberAsync(_art, sara, Ct))).Reason);
        Assert.Equal(TeamSource.ProviderGroups, (await _teams.GetTeamsAsync(Ct)).Source);
    }

    [Fact]
    public async Task Switching_back_to_Hasana_keeps_the_last_memberships_and_makes_them_editable()
    {
        await SwitchToGroupsAsync(Map("art-staff", (_art, TeamRole.Member)));
        long sara = await SignInSaraAsync();

        await _source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.Hasana }, Ct);

        Assert.Equal([("Sara Al-Qahtani", TeamRole.Member)], await MembersAsync(_art));
        await _teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = sara, Role = TeamRole.Lead }, Ct);
        await _teams.SetMemberAsync(new MembershipForm { TeamId = _engineering, PersonId = sara, Role = TeamRole.Guest }, Ct);
        Assert.Equal([("Sara Al-Qahtani", TeamRole.Lead)], await MembersAsync(_art));
        Assert.Equal(TeamSource.Hasana, (await _source.GetAsync(Ct)).Source);
    }

    [Fact]
    public async Task Every_mapping_change_and_the_team_source_switch_appear_in_the_settings_change_list()
    {
        await _source.MapGroupAsync(Map("art-staff", (_art, TeamRole.Member)), Ct);
        await _source.MapGroupAsync(Map("art-staff", (_art, TeamRole.Guest)), Ct);
        await _source.MapGroupAsync(new GroupMappingForm { Group = "directory-admins", IsWorkspaceAdmin = true }, Ct);
        await _source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct);
        long staff = (await _source.GetAsync(Ct)).Mappings.Single(mapping => mapping.Group == "art-staff").Id;
        await _source.UnmapGroupAsync(staff, Ct);
        await _source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.Hasana }, Ct);
        await _source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.Hasana }, Ct);

        IReadOnlyList<SettingChange> changes = await _settings.GetChangesAsync(Ct);

        Assert.Equal(
            [
                (OrganisationSetting.TeamSource, (string[])["ProviderGroups"], (string[])["Hasana"]),
                (OrganisationSetting.GroupMapping, ["art-staff", "Guest", "Art"], []),
                (OrganisationSetting.TeamSource, ["Hasana"], ["ProviderGroups"]),
                (OrganisationSetting.GroupMapping, [], ["directory-admins", "WorkspaceAdmin"]),
                (OrganisationSetting.GroupMapping, ["art-staff", "Member", "Art"], ["art-staff", "Guest", "Art"]),
                (OrganisationSetting.GroupMapping, [], ["art-staff", "Member", "Art"]),
                (OrganisationSetting.SignInProvider, [], [FakeSignInProvider.ISSUER, FakeSignInProvider.CLIENT_ID, "alnoor.example", "alnoor.sa"]),
            ],
            changes.Select(change => (change.Setting, change.From.ToArray(), change.To.ToArray())));
        Assert.All(changes, change => Assert.Equal("Huda Al-Harbi", change.ChangedBy));
    }

    [Fact]
    public async Task The_providers_groups_cannot_be_the_source_without_a_group_mapped_to_workspace_admin()
    {
        await _source.MapGroupAsync(Map("art-staff", (_art, TeamRole.Member)), Ct);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            _source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct));

        Assert.Equal(Refusal.NoAdminGroupMapped, refusal.Reason);
        Assert.Equal(TeamSource.Hasana, (await _source.GetAsync(Ct)).Source);
    }

    [Fact]
    public async Task The_providers_groups_cannot_be_the_source_while_no_provider_is_connected()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        ITeamSourceService source = server.Api<ITeamSourceService>(admin);
        await source.MapGroupAsync(new GroupMappingForm { Group = "directory-admins", IsWorkspaceAdmin = true }, Ct);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct));

        Assert.Equal(Refusal.NoSignInProvider, refusal.Reason);
        Assert.False((await source.GetAsync(Ct)).IsProviderConnected);
    }

    [Fact]
    public async Task Only_workspace_admins_see_or_change_the_team_source()
    {
        CookieContainer sara = new();
        await _server.SignInThroughProviderAsync(sara, SARA);
        ITeamSourceService asSara = _server.Api<ITeamSourceService>(sara);

        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => asSara.GetAsync(Ct));
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => asSara.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct));
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => asSara.MapGroupAsync(Map("art-staff", (_art, TeamRole.Lead)), Ct));
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => asSara.UnmapGroupAsync(1, Ct));
    }

    [Fact]
    public async Task A_mapping_names_a_group_a_known_team_and_a_role()
    {
        await AssertRefusedAsync(Refusal.MissingGroupName, () => _source.MapGroupAsync(Map("  ", (_art, TeamRole.Lead)), Ct));
        await AssertRefusedAsync(Refusal.UnknownTeam, () => _source.MapGroupAsync(Map("art-staff", (TestWorkspace.UNKNOWN_ID, TeamRole.Lead)), Ct));
        await AssertRefusedAsync(Refusal.MissingTeam, () => _source.MapGroupAsync(new GroupMappingForm { Group = "art-staff" }, Ct));
        await AssertRefusedAsync(Refusal.UnknownRole, () => _source.MapGroupAsync(Map("art-staff", (_art, (TeamRole)42)), Ct));
        await AssertRefusedAsync(Refusal.UnknownGroupMapping, () => _source.UnmapGroupAsync(9999, Ct));
        Assert.Empty((await _source.GetAsync(Ct)).Mappings);
    }

    [Fact]
    public async Task Mappings_list_their_group_team_and_role()
    {
        await _source.MapGroupAsync(Map("engineers", (_engineering, TeamRole.Dispatcher)), Ct);
        await _source.MapGroupAsync(new GroupMappingForm { Group = "directory-admins", IsWorkspaceAdmin = true }, Ct);

        IReadOnlyList<MappedGroup> mappings = (await _source.GetAsync(Ct)).Mappings;

        Assert.Equal(
            [("directory-admins", (long?)null, (TeamRole?)null), ("engineers", _engineering, TeamRole.Dispatcher)],
            mappings.Select(mapping => (mapping.Group, mapping.TeamId, mapping.Role)));
        Assert.Equal("Engineering", mappings.Single(mapping => mapping.Group == "engineers").TeamName);
    }

    [Fact]
    public async Task The_last_group_mapped_to_workspace_admin_cannot_be_removed_while_the_providers_groups_are_the_source()
    {
        await SwitchToGroupsAsync();
        long adminMapping = (await _source.GetAsync(Ct)).Mappings.Single(mapping => mapping.TeamId is null).Id;

        await AssertRefusedAsync(Refusal.NoAdminGroupMapped, () => _source.UnmapGroupAsync(adminMapping, Ct));
        Assert.Single((await _source.GetAsync(Ct)).Mappings);

        await _source.MapGroupAsync(new GroupMappingForm { Group = "more-admins", IsWorkspaceAdmin = true }, Ct);
        await _source.UnmapGroupAsync(adminMapping, Ct);
        Assert.Single((await _source.GetAsync(Ct)).Mappings);
    }

    [Fact]
    public async Task Removing_a_team_removes_its_group_mappings_and_never_turns_them_into_workspace_admin_mappings()
    {
        await _source.MapGroupAsync(Map("art-staff", (_art, TeamRole.Lead)), Ct);

        await using HasanaDbContext db = _server.OpenDatabase();
        await db.Database.ExecuteSqlAsync($"DELETE FROM teams WHERE id = {_art}", Ct);

        Assert.Empty((await _source.GetAsync(Ct)).Mappings);
    }

    private static GroupMappingForm Map(string group, (long TeamId, TeamRole Role) seat) => new() { Group = group, TeamId = seat.TeamId, Role = seat.Role };

    private static async Task AssertRefusedAsync(Refusal expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    /// <summary>Maps <paramref name="mappings" /> and the admin group, then makes the provider's groups the Team source.</summary>
    private async Task SwitchToGroupsAsync(params GroupMappingForm[] mappings)
    {
        foreach (GroupMappingForm mapping in mappings)
            await _source.MapGroupAsync(mapping, Ct);

        await _source.MapGroupAsync(new GroupMappingForm { Group = "directory-admins", IsWorkspaceAdmin = true }, Ct);
        await _source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct);
    }

    private async Task<long> SignInSaraAsync()
    {
        await _server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        return await PersonIdAsync(SARA.Email);
    }

    private async Task<long> PersonIdAsync(string email)
    {
        await using HasanaDbContext db = _server.OpenDatabase();
        return (await db.People.SingleAsync(person => person.Email == email, Ct)).Id;
    }

    private async Task<(string Name, TeamRole Role)[]> MembersAsync(long teamId) =>
        (await _teams.GetMembersAsync(teamId, Ct)).Select(member => (member.Name, member.Role)).ToArray();
}
