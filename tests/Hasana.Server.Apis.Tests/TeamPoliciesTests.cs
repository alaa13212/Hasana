using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Application.TeamSources;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class TeamPoliciesTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _admin = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _admin = _workspace.Admin;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_new_team_starts_with_default_policies()
    {
        long art = await CreateTeamAsync("Art");

        TeamPolicies policies = await _admin.Teams.GetPoliciesAsync(art, Ct);

        Assert.False(policies.IsLeadOnly);
        Assert.False(policies.IsClaimingAllowed);
        Assert.Equal(Team.DEFAULT_TRIAGE_TARGET_WORKING_DAYS, policies.TriageTargetWorkingDays);
        Assert.Empty(policies.Dispatchers);
        Assert.Empty(policies.Changes);
    }

    [Fact]
    public async Task Anyone_in_the_workspace_views_a_teams_policies_and_change_list()
    {
        long art = await CreateTeamAsync("Art");
        TestWorkspace.Member lead = await _workspace.AddPersonAsync("Saad Al-Qahtani");
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);
        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm
        {
            TeamId = art,
            IsLeadOnly = true,
            IsClaimingAllowed = true,
            TriageTargetWorkingDays = 3,
        }, Ct);

        TeamPolicies viewed = await outsider.Teams.GetPoliciesAsync(art, Ct);

        Assert.True(viewed.IsLeadOnly);
        Assert.True(viewed.IsClaimingAllowed);
        Assert.Equal(3, viewed.TriageTargetWorkingDays);
        Assert.Equal(3, viewed.Changes.Count);
    }

    [Fact]
    public async Task Only_the_teams_lead_or_a_lead_above_changes_its_policies()
    {
        long art = await CreateTeamAsync("Art");
        long characters = await CreateTeamAsync("Characters", art);
        TestWorkspace.Member parentLead = await _workspace.AddPersonAsync("Saad Al-Qahtani");
        TestWorkspace.Member teamLead = await _workspace.AddPersonAsync("Mona Al-Saud");
        TestWorkspace.Member dispatcher = await _workspace.AddPersonAsync("Omar Haddad");
        TestWorkspace.Member member = await _workspace.AddPersonAsync("Lina Mansour");
        TestWorkspace.Member guest = await _workspace.AddPersonAsync("Tariq Zayd");
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Nora Fahad");
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = parentLead.Id, Role = TeamRole.Lead }, Ct);
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = characters, PersonId = teamLead.Id, Role = TeamRole.Lead }, Ct);
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = characters, PersonId = dispatcher.Id, Role = TeamRole.Dispatcher }, Ct);
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = characters, PersonId = member.Id, Role = TeamRole.Member }, Ct);
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = characters, PersonId = guest.Id, Role = TeamRole.Guest }, Ct);

        await teamLead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = characters, IsLeadOnly = true, TriageTargetWorkingDays = 4 }, Ct);
        await parentLead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = characters, IsLeadOnly = true, IsClaimingAllowed = true, TriageTargetWorkingDays = 5 }, Ct);

        foreach (TestWorkspace.Member denied in new[] { _admin, dispatcher, member, guest, outsider })
        {
            await AssertRefusedAsync(Refusal.TeamPolicyChangeNotAllowed,
                () => denied.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = characters, IsLeadOnly = false, TriageTargetWorkingDays = 2 }, Ct));
        }

        TeamPolicies policies = await teamLead.Teams.GetPoliciesAsync(characters, Ct);
        Assert.True(policies.IsLeadOnly);
        Assert.True(policies.IsClaimingAllowed);
        Assert.Equal(5, policies.TriageTargetWorkingDays);
    }

    [Fact]
    public async Task Each_policy_change_is_listed_with_who_what_from_to_and_when_newest_first()
    {
        long art = await CreateTeamAsync("Art");
        TestWorkspace.Member lead = await _workspace.AddPersonAsync("Saad Al-Qahtani");
        TestWorkspace.Member mona = await _workspace.AddPersonAsync("Mona Al-Saud");
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);

        DateTimeOffset firstAt = _workspace.Server.Clock.GetUtcNow();
        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm
        {
            TeamId = art,
            IsLeadOnly = true,
            IsClaimingAllowed = false,
            TriageTargetWorkingDays = 3,
            DispatcherIds = [mona.Id],
        }, Ct);

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(10));
        DateTimeOffset secondAt = _workspace.Server.Clock.GetUtcNow();
        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm
        {
            TeamId = art,
            IsLeadOnly = true,
            IsClaimingAllowed = true,
            TriageTargetWorkingDays = 3,
            DispatcherIds = [omar.Id],
        }, Ct);

        TeamPolicies policies = await lead.Teams.GetPoliciesAsync(art, Ct);
        Assert.Equal(["Omar Haddad"], policies.Dispatchers.Select(dispatcher => dispatcher.Name));
        Assert.Equal(TeamRole.Member, (await lead.Teams.GetMembersAsync(art, Ct)).Single(member => member.PersonId == mona.Id).Role);

        Assert.Collection(policies.Changes,
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, ["Mona Al-Saud"], ["Omar Haddad"], "Saad Al-Qahtani", secondAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.MembersMayClaim, ["False"], ["True"], "Saad Al-Qahtani", secondAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, [], ["Mona Al-Saud"], "Saad Al-Qahtani", firstAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.TriageTarget, ["2"], ["3"], "Saad Al-Qahtani", firstAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.WhoAssignsInsideTeam, ["False"], ["True"], "Saad Al-Qahtani", firstAt)));
    }

    [Fact]
    public async Task Adding_or_removing_a_Dispatcher_from_the_members_list_is_logged_in_the_policy_change_list()
    {
        long art = await CreateTeamAsync("Art");
        TestWorkspace.Member lead = await _workspace.AddPersonAsync("Saad Al-Qahtani");
        TestWorkspace.Member mona = await _workspace.AddPersonAsync("Mona Al-Saud");
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);

        await lead.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = omar.Id, Role = TeamRole.Member }, Ct);
        await lead.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = mona.Id, Role = TeamRole.Dispatcher }, Ct);
        await lead.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = omar.Id, Role = TeamRole.Dispatcher }, Ct);
        await lead.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = mona.Id, Role = TeamRole.Member }, Ct);
        await lead.Teams.RemoveMemberAsync(art, omar.Id, Ct);

        TeamPolicies policies = await lead.Teams.GetPoliciesAsync(art, Ct);
        Assert.Empty(policies.Dispatchers);
        Assert.Collection(policies.Changes,
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, ["Omar Haddad"], [], "Saad Al-Qahtani", change.ChangedAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, ["Mona Al-Saud", "Omar Haddad"], ["Omar Haddad"], "Saad Al-Qahtani", change.ChangedAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, ["Mona Al-Saud"], ["Mona Al-Saud", "Omar Haddad"], "Saad Al-Qahtani", change.ChangedAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, [], ["Mona Al-Saud"], "Saad Al-Qahtani", change.ChangedAt)));
    }

    [Fact]
    public async Task A_deactivated_Dispatcher_is_left_out_and_is_one_again_once_reactivated_whatever_was_saved_meanwhile()
    {
        long art = await CreateTeamAsync("Art");
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Saad Al-Qahtani", (art, TeamRole.Lead));
        TestWorkspace.Member mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Dispatcher));
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
        IPersonService people = _workspace.Server.Api<IPersonService>(_admin.Browser);
        await people.DeactivateAsync(mona.Id, Ct);
        TeamPolicies read = await lead.Teams.GetPoliciesAsync(art, Ct);
        Assert.Empty(read.Dispatchers);

        TeamPoliciesForm form = read.ToForm();
        form.DispatcherIds = [omar.Id];
        await lead.Teams.ChangePoliciesAsync(form, Ct);

        TeamPolicies saved = await lead.Teams.GetPoliciesAsync(art, Ct);
        Assert.Equal(["Omar Haddad"], saved.Dispatchers.Select(dispatcher => dispatcher.Name));
        Assert.Empty(saved.Changes[0].From);
        Assert.Equal(["Omar Haddad"], saved.Changes[0].To);

        await people.ReactivateAsync(mona.Id, Ct);
        Assert.Equal(["Mona Al-Saud", "Omar Haddad"], (await lead.Teams.GetPoliciesAsync(art, Ct)).Dispatchers.Select(dispatcher => dispatcher.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Under_group_mapping_a_lead_changes_other_policies_while_dispatchers_follow_the_provider()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        long art = await workspace.Admin.Teams.CreateTeamAsync(new NewTeamForm { Name = "Art" }, Ct);
        TestWorkspace.Member lead = await workspace.AddPersonAsync("Saad Al-Qahtani");
        TestWorkspace.Member mona = await workspace.AddPersonAsync("Mona Al-Saud");
        await workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);
        await workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = mona.Id, Role = TeamRole.Dispatcher }, Ct);
        await SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser);
        ITeamSourceService source = workspace.Server.Api<ITeamSourceService>(workspace.Admin.Browser);
        await source.MapGroupAsync(new GroupMappingForm { Group = "directory-admins", IsWorkspaceAdmin = true }, Ct);
        await workspace.Server.SignInThroughProviderAsync(workspace.Admin.Browser, new ProviderAccount("huda-at-provider", workspace.Admin.Email, Groups: ["directory-admins"]));
        await source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct);

        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm
        {
            TeamId = art,
            IsLeadOnly = true,
            IsClaimingAllowed = true,
            TriageTargetWorkingDays = 4,
            DispatcherIds = null,
        }, Ct);

        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm
        {
            TeamId = art,
            IsLeadOnly = true,
            IsClaimingAllowed = true,
            TriageTargetWorkingDays = 4,
            DispatcherIds = [mona.Id],
        }, Ct);

        await AssertRefusedAsync(Refusal.MembershipsFollowProvider,
            () => lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = art, TriageTargetWorkingDays = 4, DispatcherIds = [] }, Ct));

        TeamPolicies policies = await lead.Teams.GetPoliciesAsync(art, Ct);
        Assert.True(policies.IsLeadOnly);
        Assert.True(policies.IsClaimingAllowed);
        Assert.Equal(4, policies.TriageTargetWorkingDays);
        Assert.Equal(["Mona Al-Saud"], policies.Dispatchers.Select(dispatcher => dispatcher.Name));
    }

    [Fact]
    public async Task Replacing_a_Dispatcher_with_another_person_sharing_the_same_name_is_logged()
    {
        long art = await CreateTeamAsync("Art");
        TestWorkspace.Member lead = await _workspace.AddPersonAsync("Saad Al-Qahtani");
        TestWorkspace.Member monaOne = await _workspace.AddPersonAsync("Mona Al-Saud");
        TestWorkspace.Member monaTwo = await _workspace.AddPersonAsync("Mona Al-Saud");
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);

        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = art, DispatcherIds = [monaOne.Id] }, Ct);
        await lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = art, DispatcherIds = [monaTwo.Id] }, Ct);

        TeamPolicies policies = await lead.Teams.GetPoliciesAsync(art, Ct);
        Assert.Equal([monaTwo.Id], policies.Dispatchers.Select(dispatcher => dispatcher.PersonId));
        Assert.Collection(policies.Changes,
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, ["Mona Al-Saud"], ["Mona Al-Saud"], "Saad Al-Qahtani", change.ChangedAt)),
            change => AssertChange(change, new ExpectedChange(TeamPolicy.Dispatchers, [], ["Mona Al-Saud"], "Saad Al-Qahtani", change.ChangedAt)));
    }

    [Fact]
    public async Task Invalid_triage_target_and_unknown_team_or_person_are_refused()
    {
        long art = await CreateTeamAsync("Art");
        TestWorkspace.Member lead = await _workspace.AddPersonAsync("Saad Al-Qahtani");
        await _admin.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);

        await AssertRefusedAsync(Refusal.UnknownTeam, () => lead.Teams.GetPoliciesAsync(TestWorkspace.UNKNOWN_ID, Ct));
        await AssertRefusedAsync(Refusal.UnknownTeam, () => lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
        await AssertRefusedAsync(Refusal.InvalidTriageTarget, () => lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = art, TriageTargetWorkingDays = 0 }, Ct));
        await AssertRefusedAsync(Refusal.UnknownPerson, () => lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = art, DispatcherIds = [TestWorkspace.UNKNOWN_ID] }, Ct));
    }

    private static void AssertChange(PolicyChange change, ExpectedChange expected)
    {
        Assert.Equal(expected.Policy, change.Policy);
        Assert.Equal(expected.From, change.From);
        Assert.Equal(expected.To, change.To);
        Assert.Equal(expected.ChangedBy, change.ChangedBy);
        Assert.Equal(expected.ChangedAt, change.ChangedAt);
    }

    private static async Task AssertRefusedAsync(Refusal expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    private Task<long> CreateTeamAsync(string name, long? parentId = null) =>
        _admin.Teams.CreateTeamAsync(new NewTeamForm { Name = name, ParentId = parentId }, Ct);

    private readonly record struct ExpectedChange(TeamPolicy Policy, string[] From, string[] To, string ChangedBy, DateTimeOffset ChangedAt);
}
