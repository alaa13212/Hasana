using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The mapping of the crawled Asana projects to teams, their sign-off by leads, and the People table.</summary>
public sealed class AsanaMappingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string MEMBERSHIPS = "workspaces/100/workspace_memberships";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;
    private TestWorkspace.Member _member = null!;
    private TestWorkspace.Member _secondAdmin = null!;
    private long _art;
    private long _games;
    private long _concept;

    private IAsanaMappingService Mapping => Of(_workspace.Admin);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        _crawl = new AsanaCrawlDriver(_workspace);
        _art = await _workspace.CreateTeamAsync("Art");
        _games = await _workspace.CreateTeamAsync("Games");
        _concept = await _workspace.CreateTeamAsync("Concept", _art);
        _lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _member = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _secondAdmin = await _workspace.AddAdminAsync("Omar Khalid");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Every_crawled_project_gets_a_row_prefilled_with_the_best_team_name_match()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "art studio"), ("1003", "Lobby", "Lobby crew"), ("1004", "Loose", null));
        await _crawl.CrawlAsync();

        AsanaMappingView view = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);

        Assert.Equal([("Lobby", "Lobby crew", null), ("Loose", null, null), ("Old site", "art studio", "Art"), ("Spring release", "Art", "Art")],
            view.Projects.Select(row => (row.ProjectName, row.AsanaTeamName, row.TeamName)));
        Assert.All(view.Projects, row => Assert.Equal(MappingSignOff.Awaiting, row.SignOff));
        Assert.Equal([new UnmatchedAsanaTeam("Lobby crew", 1)], view.UnmatchedTeams);
        Assert.Equal(_art, view.Projects.Single(row => row.ProjectName == "Spring release").TeamId);
        Assert.All(view.Projects, row => Assert.False(row.IsArchived));
    }

    [Fact]
    public async Task A_project_left_out_of_the_crawl_gets_no_row()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        await _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        AsanaImportView chosen = await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await _crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = chosen.Projects.Single(project => project.Name == "Old site").Id }, Ct);
        await _crawl.CrawlAgainAsync();

        Assert.Equal(["Spring release"], (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Projects.Select(row => row.ProjectName));
    }

    [Fact]
    public async Task Only_a_workspace_admin_changes_a_rows_team_makes_a_team_or_chooses_how_a_person_arrives()
    {
        await CrawlOneAsync();
        IAsanaMappingService lead = Of(_lead);
        Func<Task>[] calls =
        [
            () => lead.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = 1, TeamId = _games }, Ct),
            () => lead.CreateTeamAsync(new NewMappedTeamForm { AsanaTeamName = "Art" }, Ct),
            () => lead.ChooseArrivalAsync(new UserArrivalChoice { UserId = 1, Arrival = PersonArrival.Deactivated }, Ct),
        ];

        foreach (Func<Task> call in calls)
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, call);
    }

    [Fact]
    public async Task A_lead_and_an_admin_watching_the_mapping_hear_of_a_sign_off_and_a_stranger_cannot_watch_it()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");
        ChangeSignal onAdmin = new();
        await using IAsyncDisposable adminWatch = await _workspace.Server.ChangeFeed(_workspace.Admin.Browser).WatchAsync(LiveItem.ImportMapping, onAdmin.SignalAsync);
        ChangeSignal onLead = new();
        await using IAsyncDisposable leadWatch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(LiveItem.ImportMapping, onLead.SignalAsync);

        await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = project }, Ct);

        await onAdmin.WaitAsync();
        await onLead.WaitAsync();
        await using HubConnection stranger = _workspace.Server.Connect(_member.Browser);
        await stranger.StartAsync(Ct);
        await Assert.ThrowsAsync<HubException>(() => stranger.InvokeAsync(LiveUpdateMessages.WATCH, LiveItem.ImportMapping, Ct));
    }

    [Fact]
    public async Task A_lead_sees_and_signs_only_their_own_rows_and_a_stranger_sees_nothing()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Games"));
        await _crawl.CrawlAsync();

        AsanaMappingView ofLead = await Of(_lead).GetAsync(new AsanaMappingQuery(), Ct);

        Assert.Equal(["Spring release"], ofLead.Projects.Select(row => row.ProjectName));
        Assert.Empty(ofLead.UnmatchedTeams);
        Assert.Empty(ofLead.Users);
        Assert.True(ofLead.Projects.Single().CanSignOff);
        Assert.Equal(["Lina Haddad"], ofLead.Projects.Single().Signers.Select(signer => signer.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Of(_member).GetAsync(new AsanaMappingQuery(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotMappingSigner, () => Of(_member).SignOffAsync(new ProjectSignOff { ProjectId = ProjectId(ofLead, "Spring release") }, Ct));
    }

    [Fact]
    public async Task A_lead_signs_off_a_row_and_a_change_of_team_clears_the_sign_off()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");

        AsanaMappingView signed = await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = project }, Ct);

        ProjectMappingRow row = signed.Projects.Single();
        Assert.Equal((MappingSignOff.SignedOff, "Lina Haddad", _workspace.Server.Clock.GetUtcNow()), (row.SignOff, row.DecidedBy!.Name, row.DecidedAt));

        AsanaMappingView changed = await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = project, TeamId = _games }, Ct);

        row = changed.Projects.Single();
        Assert.Equal(("Games", MappingSignOff.Awaiting, null), (row.TeamName, row.SignOff, row.DecidedBy));
        Assert.True(row.IsSignedByAdmins);
        Assert.Empty((await Of(_lead).GetAsync(new AsanaMappingQuery(), Ct)).Projects);
    }

    [Fact]
    public async Task The_mapping_counts_a_leads_rows_that_await_sign_off_and_those_sent_back_and_the_import_shows_where_each_stands()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        await _crawl.CrawlAsync();
        AsanaMappingView before = await Of(_lead).GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal((2, 0), (before.AwaitingCount, before.SentBackCount));

        await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = ProjectId(before, "Spring release") }, Ct);
        AsanaMappingView after = await Of(_lead).SendBackAsync(new ProjectSendBack { ProjectId = ProjectId(before, "Old site"), Note = "Wrong team" }, Ct);

        Assert.Equal((0, 1), (after.AwaitingCount, after.SentBackCount));
        Assert.Equal([MappingSignOff.SentBack, MappingSignOff.SignedOff], (await _crawl.Import.GetAsync(Ct)).Projects.OrderBy(project => project.Name).Select(project => project.SignOff));
    }

    [Fact]
    public async Task A_row_sent_back_keeps_its_note_until_an_admin_changes_the_team_and_every_other_admin_is_told()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingSendBackNote, () => Of(_lead).SendBackAsync(new ProjectSendBack { ProjectId = project, Note = " " }, Ct));

        AsanaMappingView sent = await Of(_lead).SendBackAsync(new ProjectSendBack { ProjectId = project, Note = "This belongs to Games" }, Ct);

        Assert.Equal((MappingSignOff.SentBack, "This belongs to Games"), (sent.Projects.Single().SignOff, sent.Projects.Single().Note));
        Assert.Equal(["Spring release"], await SentBackToAsync(_workspace.Admin));
        Assert.Equal(["Spring release"], await SentBackToAsync(_secondAdmin));
        Assert.Empty(await SentBackToAsync(_lead));
        Assert.Contains("Lina Haddad", (await NoticesAsync(_secondAdmin, NoticeKind.MappingSentBack)).Single().Text);

        AsanaMappingView moved = await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = project, TeamId = _games }, Ct);

        Assert.Equal((MappingSignOff.Awaiting, null), (moved.Projects.Single().SignOff, moved.Projects.Single().Note));
        Assert.Empty(await SentBackToAsync(_workspace.Admin));
        Assert.Empty(await SentBackToAsync(_secondAdmin));
    }

    [Fact]
    public async Task A_row_whose_team_has_no_lead_is_signed_by_the_nearest_lead_above_else_by_any_workspace_admin()
    {
        _crawl.Offer(("1001", "Spring release", "Concept"), ("1002", "Old site", "Games"), ("1003", "Lobby", "Lobby crew"));
        await _crawl.CrawlAsync();
        AsanaMappingView view = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);

        ProjectMappingRow underLead = view.Projects.Single(row => row.ProjectName == "Spring release");
        ProjectMappingRow leadless = view.Projects.Single(row => row.ProjectName == "Old site");
        ProjectMappingRow unplaced = view.Projects.Single(row => row.ProjectName == "Lobby");

        Assert.Equal(["Lina Haddad"], underLead.Signers.Select(signer => signer.Name));
        Assert.Equal(_concept, underLead.TeamId);
        Assert.Equal((false, false), (underLead.IsSignedByAdmins, underLead.CanSignOff));
        Assert.Equal((0, true, true), (leadless.Signers.Count, leadless.IsSignedByAdmins, leadless.CanSignOff));
        Assert.Equal((0, false, false), (unplaced.Signers.Count, unplaced.IsSignedByAdmins, unplaced.CanSignOff));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotMappingSigner, () => Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = leadless.ProjectId }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectHasNoTeam, () => Mapping.SignOffAsync(new ProjectSignOff { ProjectId = unplaced.ProjectId }, Ct));

        AsanaMappingView signed = await Of(_secondAdmin).SignOffAsync(new ProjectSignOff { ProjectId = leadless.ProjectId }, Ct);

        Assert.Equal(MappingSignOff.SignedOff, signed.Projects.Single(row => row.ProjectName == "Old site").SignOff);
    }

    [Fact]
    public async Task A_lead_who_sent_a_row_back_may_sign_it_off_later()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");
        await Of(_lead).SendBackAsync(new ProjectSendBack { ProjectId = project, Note = "Wrong team" }, Ct);

        AsanaMappingView signed = await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = project }, Ct);

        Assert.Equal((MappingSignOff.SignedOff, null), (signed.Projects.Single().SignOff, signed.Projects.Single().Note));
    }

    [Fact]
    public async Task Each_lead_and_each_admin_without_a_lead_is_told_once_of_all_their_rows_awaiting_sign_off()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Concept"), ("1003", "Pong", "Games"), ("1004", "Lobby", "Lobby crew"));
        await _crawl.CrawlAsync();

        Assert.Equal([2], await AwaitingAsync(_lead));
        Assert.Equal([1], await AwaitingAsync(_workspace.Admin));
        Assert.Equal([1], await AwaitingAsync(_secondAdmin));
        Assert.Empty(await AwaitingAsync(_member));

        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Lobby"), TeamId = _art }, Ct);

        Assert.Equal([3], await AwaitingAsync(_lead));
    }

    [Fact]
    public async Task A_top_level_empty_team_is_made_for_an_unmatched_Asana_team_and_takes_its_projects()
    {
        _crawl.Offer(("1001", "Spring release", "Lobby crew"), ("1002", "Old site", "Lobby crew"), ("1003", "Pong", "Games"));
        await _crawl.CrawlAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaTeam, () => Mapping.CreateTeamAsync(new NewMappedTeamForm { AsanaTeamName = "Games" }, Ct));
        Assert.Equal(2, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).UnmatchedTeams.Single().Projects);

        AsanaMappingView view = await Mapping.CreateTeamAsync(new NewMappedTeamForm { AsanaTeamName = "Lobby crew" }, Ct);

        Assert.Empty(view.UnmatchedTeams);
        Assert.All(view.Projects.Where(row => row.AsanaTeamName == "Lobby crew"), row => Assert.Equal(("Lobby crew", MappingSignOff.Awaiting, true), (row.TeamName, row.SignOff, row.IsSignedByAdmins)));
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Team team = await db.Teams.SingleAsync(candidate => candidate.Name == "Lobby crew", Ct);
        Assert.Null(team.ParentId);
        Assert.False(await db.TeamMemberships.AnyAsync(membership => membership.TeamId == team.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaTeam, () => Mapping.CreateTeamAsync(new NewMappedTeamForm { AsanaTeamName = "Lobby crew" }, Ct));
        Assert.Equal([3], await AwaitingAsync(_secondAdmin));
    }

    [Fact]
    public async Task Asana_users_join_the_person_with_the_same_email_ignoring_case_and_a_deactivated_one_stays_deactivated()
    {
        TestWorkspace.Member gone = await _workspace.AddPersonAsync("Hana Gone");
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.People.Where(person => person.Id == gone.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, _workspace.Server.Clock.GetUtcNow()), Ct);
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Lina", _lead.Email.ToUpperInvariant()), ("602", "Hana", gone.Email), ("603", "New Person", "new.person@alnoor.example")]);
        await _crawl.CrawlAsync();

        IReadOnlyList<AsanaUserRow> users = (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Users;

        AsanaUserRow lina = users.Single(user => user.Name == "Lina");
        Assert.Equal(("Lina Haddad", null, false), (lina.Joins!.Name, lina.Arrival, lina.CanChoose));
        AsanaUserRow hana = users.Single(user => user.Name == "Hana");
        Assert.Equal(("Hana Gone", PersonArrival.Deactivated, true, false), (hana.Joins!.Name, hana.Arrival, hana.IsJoinedDeactivated, hana.CanChoose));
        AsanaUserRow created = users.Single(user => user.Name == "New Person");
        Assert.Equal((null, PersonArrival.AwaitsInvite, true), (created.Joins, created.Arrival, created.CanChoose));
        Assert.Equal(("new.person@alnoor.example", false, true), (created.Email, created.IsGuest, created.IsActive));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUserArrivalFixed, () => Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = lina.UserId, Arrival = PersonArrival.Deactivated }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUserArrivalFixed, () => Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = hana.UserId, Arrival = PersonArrival.AwaitsInvite }, Ct));
    }

    [Fact]
    public async Task Members_await_an_invite_guests_and_leavers_arrive_deactivated_a_user_without_email_is_fixed_and_each_other_choice_changes()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Member", "member@alnoor.example"), ("602", "Guest", "guest@alnoor.example"), ("603", "Leaver", "leaver@alnoor.example"), ("604", "Nameless", null)],
            """{"data":[{"user":{"gid":"601"},"is_active":true,"is_guest":false},{"user":{"gid":"602"},"is_active":true,"is_guest":true},{"user":{"gid":"603"},"is_active":false,"is_guest":false}]}""");
        await _crawl.CrawlAsync();

        IReadOnlyList<AsanaUserRow> users = (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Users;

        Assert.Equal([("Guest", PersonArrival.Deactivated, true), ("Leaver", PersonArrival.Deactivated, true), ("Member", PersonArrival.AwaitsInvite, true), ("Nameless", PersonArrival.Deactivated, false)],
            users.Select(user => (user.Name, user.Arrival!.Value, user.CanChoose)));
        Assert.Equal([(true, true), (false, false)], users.Where(user => user.Name is "Guest" or "Leaver").Select(user => (user.IsGuest, user.IsActive)));
        long guest = users.Single(user => user.Name == "Guest").UserId;
        long nameless = users.Single(user => user.Name == "Nameless").UserId;

        AsanaMappingView changed = await Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = guest, Arrival = PersonArrival.AwaitsSignIn }, Ct);

        Assert.Equal(PersonArrival.AwaitsSignIn, changed.Users.Single(user => user.UserId == guest).Arrival);
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUserArrivalFixed, () => Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = nameless, Arrival = PersonArrival.AwaitsInvite }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaUser, () => Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = TestWorkspace.UNKNOWN_ID, Arrival = PersonArrival.Deactivated }, Ct));
    }

    [Fact]
    public async Task A_workspace_with_a_sign_in_provider_has_members_await_sign_in_instead_of_an_invite()
    {
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            db.SignInProviders.Add(new SignInProvider { Issuer = "https://idp.example", ClientId = "hasana", ConnectedAt = _workspace.Server.Clock.GetUtcNow() });
            await db.SaveChangesAsync(Ct);
        }

        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Member", "member@alnoor.example")]);
        await _crawl.CrawlAsync();

        Assert.Equal(PersonArrival.AwaitsSignIn, (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Users.Single().Arrival);
    }

    [Fact]
    public async Task A_crawl_after_a_finished_one_adds_rows_for_what_is_new_and_keeps_the_rest_as_they_are()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Member", "member@alnoor.example")]);
        await _crawl.CrawlAsync();
        AsanaMappingView first = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = ProjectId(first, "Spring release") }, Ct);
        await Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = first.Users.Single().UserId, Arrival = PersonArrival.Deactivated }, Ct);

        _crawl.Offer(("1001", "Spring release", "Games"), ("1002", "Old site", "Art"));
        _crawl.Staff([("601", "Member", "member@alnoor.example"), ("602", "Newcomer", "newcomer@alnoor.example")]);
        await _crawl.CrawlAgainAsync();

        AsanaMappingView again = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal([("Old site", "Art", MappingSignOff.Awaiting), ("Spring release", "Art", MappingSignOff.SignedOff)], again.Projects.Select(row => (row.ProjectName, row.TeamName, row.SignOff)));
        Assert.Equal([("Member", PersonArrival.Deactivated), ("Newcomer", PersonArrival.AwaitsInvite)], again.Users.Select(user => (user.Name, user.Arrival!.Value)));
        Assert.Equal([1], await AwaitingAsync(_lead));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_user_whose_membership_Asana_refuses_or_leaves_out_arrives_deactivated_with_the_reason_until_an_admin_chooses_otherwise(bool isRefused)
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Noura", "noura@alnoor.example")], """{"data":[]}""");
        if (isRefused)
            _crawl.Asana.Errors[MEMBERSHIPS] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAsync();

        AsanaUserRow noura = await UserAsync("Noura");
        Assert.Equal((PersonArrival.Deactivated, true, true), (noura.Arrival, noura.CanChoose, noura.IsMembershipUnknown));
        Assert.Equal((false, true), (noura.IsGuest, noura.IsActive));

        await Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = noura.UserId, Arrival = PersonArrival.AwaitsInvite }, Ct);
        await _crawl.CrawlAgainAsync();

        noura = await UserAsync("Noura");
        Assert.Equal((PersonArrival.AwaitsInvite, true), (noura.Arrival, noura.IsMembershipUnknown));
    }

    [Theory]
    [InlineData("is_active", true)]
    [InlineData("is_guest", false)]
    public async Task A_user_whose_membership_leaves_out_one_of_its_two_flags_arrives_deactivated_as_unknown(string flag, bool isSet)
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        JsonObject membership = new() { ["user"] = new JsonObject { ["gid"] = "601" }, [flag] = isSet };
        _crawl.Staff([("601", "Noura", "noura@alnoor.example")], new JsonObject { ["data"] = new JsonArray(membership) }.ToJsonString());
        await _crawl.CrawlAsync();

        AsanaUserRow noura = await UserAsync("Noura");
        Assert.Equal((PersonArrival.Deactivated, true, true), (noura.Arrival, noura.CanChoose, noura.IsMembershipUnknown));
    }

    [Theory]
    [InlineData(true, false, false, PersonArrival.AwaitsInvite)]
    [InlineData(true, false, true, PersonArrival.AwaitsSignIn)]
    [InlineData(true, true, false, PersonArrival.Deactivated)]
    [InlineData(true, true, true, PersonArrival.Deactivated)]
    [InlineData(false, false, false, PersonArrival.Deactivated)]
    [InlineData(false, false, true, PersonArrival.Deactivated)]
    public async Task An_unknown_user_a_later_crawl_shows_to_be_a_member_keeps_a_choice_to_arrive_active_and_a_guest_or_leaver_does_not(bool isActive, bool isGuest, bool isChosen, PersonArrival expected)
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Noura", "noura@alnoor.example")], Memberships());
        await _crawl.CrawlAsync();
        AsanaUserRow noura = await UserAsync("Noura");
        Assert.True(noura.IsMembershipUnknown);
        if (isChosen)
            await Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = noura.UserId, Arrival = PersonArrival.AwaitsSignIn }, Ct);

        _crawl.Asana.Changed[MEMBERSHIPS] = Memberships(("601", isActive, isGuest));
        await _crawl.CrawlAgainAsync();

        noura = await UserAsync("Noura");
        Assert.Equal((expected, isActive, isGuest, false), (noura.Arrival, noura.IsActive, noura.IsGuest, noura.IsMembershipUnknown));
    }

    [Fact]
    public async Task A_later_crawl_that_gives_no_email_keeps_the_known_one_so_the_user_still_joins_their_person()
    {
        TestWorkspace.Member imported = await _workspace.AddPersonAsync("Noura");
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Noura", imported.Email), ("602", "Sami", "sami@alnoor.example")]);
        await _crawl.CrawlAsync();

        _crawl.Staff([("601", "Noura", null), ("602", "Sami", null)]);
        await _crawl.CrawlAgainAsync();

        AsanaUserRow noura = await UserAsync("Noura");
        Assert.Equal((imported.Email, imported.Id), (noura.Email, noura.Joins?.Id));
        AsanaUserRow sami = await UserAsync("Sami");
        Assert.Equal(("sami@alnoor.example", PersonArrival.AwaitsInvite, true), (sami.Email, sami.Arrival, sami.CanChoose));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_user_whose_email_changes_in_Asana_still_joins_the_person_they_joined_also_a_deactivated_one(bool isDeactivated)
    {
        TestWorkspace.Member imported = await _workspace.AddPersonAsync("Noura");
        if (isDeactivated)
        {
            await using HasanaDbContext db = _workspace.Server.OpenDatabase();
            await db.People.Where(person => person.Id == imported.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, _workspace.Server.Clock.GetUtcNow()), Ct);
        }

        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Noura", imported.Email)]);
        await _crawl.CrawlAsync();

        _crawl.Staff([("601", "Noura", "noura.new@alnoor.example")]);
        await _crawl.CrawlAgainAsync();

        AsanaUserRow noura = await UserAsync("Noura");
        Assert.Equal((imported.Email, imported.Id, isDeactivated), (noura.Email, noura.Joins?.Id, noura.IsJoinedDeactivated));
    }

    [Fact]
    public async Task An_email_Asana_now_gives_another_user_is_theirs_and_both_users_take_what_the_crawl_gives()
    {
        TestWorkspace.Member first = await _workspace.AddPersonAsync("First");
        TestWorkspace.Member second = await _workspace.AddPersonAsync("Second");
        TestWorkspace.Member third = await _workspace.AddPersonAsync("Third");
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "A", first.Email), ("602", "B", second.Email), ("603", "C", third.Email), ("604", "D", "d@alnoor.example"), ("605", "E", "e@alnoor.example")]);
        await _crawl.CrawlAsync();

        _crawl.Staff([("601", "A", second.Email), ("602", "B", first.Email), ("603", "C", "c@alnoor.example"), ("604", "D", third.Email), ("605", "E", null), ("606", "F", "e@alnoor.example")]);
        await _crawl.CrawlAgainAsync();

        Assert.Equal(
            [("A", second.Email, second.Id), ("B", first.Email, first.Id), ("C", "c@alnoor.example", null), ("D", third.Email, third.Id), ("E", null, null), ("F", "e@alnoor.example", null)],
            (await UsersAsync()).Select(user => (user.Name, user.Email, user.Joins?.Id)));
    }

    [Fact]
    public async Task A_later_crawl_brings_a_known_users_facts_up_to_date_and_works_out_again_an_arrival_nobody_chose()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Guest later", "a@alnoor.example"), ("602", "Left later", "b@alnoor.example"), ("603", "Unlisted later", "c@alnoor.example"), ("604", "Old name", "d@alnoor.example"), ("605", "Back later", "e@alnoor.example")],
            Memberships(("601", true, false), ("602", true, false), ("603", true, false), ("604", true, false), ("605", false, false)));
        await _crawl.CrawlAsync();
        Assert.Equal([PersonArrival.Deactivated, PersonArrival.AwaitsInvite, PersonArrival.AwaitsInvite, PersonArrival.AwaitsInvite, PersonArrival.AwaitsInvite], (await UsersAsync()).Select(user => user.Arrival!.Value));

        _crawl.Staff([("601", "Guest later", "a@alnoor.example"), ("602", "Left later", "b@alnoor.example"), ("604", "New name", "new@alnoor.example"), ("605", "Back later", "e@alnoor.example")],
            Memberships(("601", true, true), ("602", false, false), ("603", true, false), ("604", true, false), ("605", true, false)));
        await _crawl.CrawlAgainAsync();

        Assert.Equal(
            [
                ("Back later", "e@alnoor.example", false, true, PersonArrival.AwaitsInvite),
                ("Guest later", "a@alnoor.example", true, true, PersonArrival.Deactivated),
                ("Left later", "b@alnoor.example", false, false, PersonArrival.Deactivated),
                ("New name", "new@alnoor.example", false, true, PersonArrival.AwaitsInvite),
                ("Unlisted later", "c@alnoor.example", false, false, PersonArrival.Deactivated),
            ],
            (await UsersAsync()).Select(user => (user.Name, user.Email, user.IsGuest, user.IsActive, user.Arrival!.Value)));
    }

    [Theory]
    [InlineData(MEMBERSHIPS)]
    [InlineData("workspaces/100/users")]
    public async Task A_list_refused_to_a_later_crawl_never_makes_a_known_user_more_trusted(string refused)
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Guest", "a@alnoor.example"), ("602", "Leaver", "b@alnoor.example"), ("603", "Member", "c@alnoor.example")],
            Memberships(("601", true, true), ("602", false, false), ("603", true, false)));
        await _crawl.CrawlAsync();

        _crawl.Asana.Changed[MEMBERSHIPS] = Memberships(("601", true, true), ("602", false, false), ("603", false, false));
        _crawl.Asana.Errors[refused] = HttpStatusCode.Forbidden;
        await _crawl.CrawlAgainAsync();

        IReadOnlyList<AsanaUserRow> users = await UsersAsync();
        Assert.All(users, user => Assert.Equal(PersonArrival.Deactivated, user.Arrival));
        bool isMembershipRefused = refused == MEMBERSHIPS;
        Assert.Equal([("Guest", true, true, false), ("Leaver", false, false, false), ("Member", false, isMembershipRefused, isMembershipRefused)],
            users.Select(user => (user.Name, user.IsGuest, user.IsActive, user.IsMembershipUnknown)));
    }

    [Theory]
    [InlineData("noura\u0007@alnoor.example")]
    [InlineData("Noura <noura@alnoor.example>")]
    [InlineData("noura")]
    public async Task An_Asana_email_nobody_could_sign_in_with_counts_as_missing(string email)
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Noura", email), ("602", "Sami", " Sami@AlNoor.example ")]);

        await _crawl.CrawlAsync();

        Assert.Equal([("Noura", null), ("Sami", "sami@alnoor.example")], (await UsersAsync()).Select(user => (user.Name, user.Email)));
    }

    [Fact]
    public async Task A_chosen_arrival_stays_through_later_crawls_but_a_choice_to_arrive_active_ends_when_the_user_leaves_Asana_becomes_a_guest_or_loses_their_email()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        (string Gid, string Name, string? Email)[] staff = [("601", "Chosen guest", "a@alnoor.example"), ("602", "Known leaver", "b@alnoor.example"), ("603", "Leaves", "c@alnoor.example"), ("604", "No email", "d@alnoor.example"), ("605", "Off", "e@alnoor.example"), ("606", "Turns guest", "f@alnoor.example")];
        _crawl.Staff(staff, Memberships(("601", true, true), ("602", false, false), ("603", true, false), ("604", true, false), ("605", true, false), ("606", true, false)));
        await _crawl.CrawlAsync();
        foreach (AsanaUserRow user in await UsersAsync())
            await Mapping.ChooseArrivalAsync(new UserArrivalChoice { UserId = user.UserId, Arrival = user.Name == "Off" ? PersonArrival.Deactivated : PersonArrival.AwaitsSignIn }, Ct);

        staff[3].Email = null;
        _crawl.Staff([.. staff, ("607", "Took email", "d@alnoor.example")],
            Memberships(("601", true, true), ("602", false, false), ("603", false, false), ("604", true, false), ("605", true, false), ("606", true, true), ("607", true, false)));
        await _crawl.CrawlAgainAsync();

        Assert.Equal(
            [
                ("Chosen guest", PersonArrival.AwaitsSignIn),
                ("Known leaver", PersonArrival.AwaitsSignIn),
                ("Leaves", PersonArrival.Deactivated),
                ("No email", PersonArrival.Deactivated),
                ("Off", PersonArrival.Deactivated),
                ("Took email", PersonArrival.AwaitsInvite),
                ("Turns guest", PersonArrival.Deactivated),
            ],
            (await UsersAsync()).Select(user => (user.Name, user.Arrival!.Value)));
    }

    [Fact]
    public async Task A_person_already_imported_stays_as_they_are_when_they_leave_Asana_and_their_row_says_they_are_inactive_there()
    {
        TestWorkspace.Member imported = await _workspace.AddPersonAsync("Noura");
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Noura", imported.Email)]);
        await _crawl.CrawlAsync();

        _crawl.Staff([("601", "Noura", imported.Email)], Memberships(("601", false, false)));
        await _crawl.CrawlAgainAsync();

        AsanaUserRow noura = await UserAsync("Noura");
        Assert.Equal((imported.Id, false, false, null), (noura.Joins!.Id, noura.IsJoinedDeactivated, noura.IsActive, noura.Arrival));
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Null((await db.People.SingleAsync(person => person.Id == imported.Id, Ct)).DeactivatedAt);
    }

    [Fact]
    public async Task A_sign_off_racing_a_change_of_team_never_leaves_a_row_signed_off_for_the_team_it_left()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");

        Task signing = Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = project }, Ct);
        Task changing = Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = project, TeamId = _games }, Ct);
        await Task.WhenAll(signing.ContinueWith(_ => { }, Ct), changing);

        ProjectMappingRow row = (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Projects.Single();
        Assert.Equal(("Games", MappingSignOff.Awaiting), (row.TeamName, row.SignOff));
    }

    [Fact]
    public async Task A_retired_team_is_matched_to_nothing_and_cannot_be_chosen()
    {
        ITeamRemovalService removals = _workspace.Server.Api<ITeamRemovalService>(_workspace.Admin.Browser);
        await removals.RetireAsync(_concept, Ct);
        await removals.RetireAsync(_art, Ct);
        await CrawlOneAsync();

        ProjectMappingRow row = (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Projects.Single(project => project.ProjectName == "Spring release");

        Assert.Null(row.TeamId);
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = row.ProjectId, TeamId = _art }, Ct));
    }

    [Fact]
    public async Task Choosing_a_team_that_does_not_exist_or_a_row_that_does_not_exist_is_refused()
    {
        await CrawlOneAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = project, TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = project }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaProject, () => Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = TestWorkspace.UNKNOWN_ID, TeamId = _art }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaProject, () => Mapping.SignOffAsync(new ProjectSignOff { ProjectId = TestWorkspace.UNKNOWN_ID }, Ct));
    }

    [Fact]
    public async Task Choosing_another_workspace_removes_the_rows_of_the_old_one()
    {
        await CrawlOneAsync();
        _crawl.Asana.Changed["workspaces/200/projects"] = """{"data":[]}""";
        await _crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);

        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "200" }, Ct);

        AsanaMappingView view = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Empty(view.Projects);
        Assert.Empty(view.Users);
    }

    [Fact]
    public async Task A_lead_keeps_one_notice_that_counts_the_rows_awaiting_them_now_and_loses_it_when_none_do()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"), ("1003", "Pong", "Art"));
        await _crawl.CrawlAsync();
        AsanaMappingView view = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        Assert.Equal([3], await AwaitingAsync(_lead));

        await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = ProjectId(view, "Spring release") }, Ct);
        Assert.Equal([2], await AwaitingAsync(_lead));

        await Of(_lead).SendBackAsync(new ProjectSendBack { ProjectId = ProjectId(view, "Old site"), Note = "Wrong team" }, Ct);
        Assert.Equal([1], await AwaitingAsync(_lead));

        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = ProjectId(view, "Pong"), TeamId = _games }, Ct);
        Assert.Empty(await AwaitingAsync(_lead));
        Assert.Equal(["Old site"], await SentBackToAsync(_workspace.Admin));

        await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = ProjectId(view, "Old site") }, Ct);
        Assert.Empty(await SentBackToAsync(_workspace.Admin));

        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = ProjectId(view, "Pong"), TeamId = _art }, Ct);
        Assert.Equal([1], await AwaitingAsync(_lead));
    }

    [Fact]
    public async Task A_sent_back_row_sent_back_again_leaves_one_notice_for_each_admin()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");

        await Of(_lead).SendBackAsync(new ProjectSendBack { ProjectId = project, Note = "One" }, Ct);
        await Of(_lead).SendBackAsync(new ProjectSendBack { ProjectId = project, Note = "Two" }, Ct);

        Assert.Equal(["Spring release"], await SentBackToAsync(_workspace.Admin));
        Assert.Equal(["Spring release"], await SentBackToAsync(_secondAdmin));
    }

    [Fact]
    public async Task A_lead_whose_rows_all_went_to_another_team_sees_an_empty_page_and_may_still_watch_it_while_a_stranger_may_not()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");
        await Mapping.ChangeTeamAsync(new ProjectTeamChoice { ProjectId = project, TeamId = _games }, Ct);

        AsanaMappingView view = await Of(_lead).GetAsync(new AsanaMappingQuery(), Ct);

        Assert.Equal((0, 0), (view.Projects.Count, view.ProjectCount));
        await using HubConnection lead = _workspace.Server.Connect(_lead.Browser);
        await lead.StartAsync(Ct);
        await lead.InvokeAsync(LiveUpdateMessages.WATCH, LiveItem.ImportMapping, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Of(_member).GetAsync(new AsanaMappingQuery(), Ct));
    }

    [Fact]
    public async Task A_person_who_signed_a_row_may_open_the_page_after_they_stop_leading()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        await _crawl.CrawlAsync();
        long project = ProjectId(await Mapping.GetAsync(new AsanaMappingQuery(), Ct), "Spring release");
        await Of(_lead).SignOffAsync(new ProjectSignOff { ProjectId = project }, Ct);
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.TeamMemberships.Where(membership => membership.PersonId == _lead.Id).ExecuteUpdateAsync(set => set.SetProperty(membership => membership.Role, TeamRole.Member), Ct);

        AsanaMappingView view = await Of(_lead).GetAsync(new AsanaMappingQuery(), Ct);

        Assert.Empty(view.Projects);
    }

    [Fact]
    public async Task The_project_rows_and_the_people_table_come_a_page_at_a_time_and_a_lead_reads_only_their_own_rows()
    {
        _crawl.Offer(Enumerable.Range(0, AsanaMappingQuery.PAGE_SIZE + 1).Select(index => ($"{2000 + index}", $"Project {index:000}", (string?)(index == 0 ? "Games" : "Art"))).ToArray());
        _crawl.Staff(Enumerable.Range(0, AsanaMappingQuery.PAGE_SIZE + 1).Select(index => ($"{700 + index}", $"User {index:000}", (string?)$"user{index}@alnoor.example")).ToArray());
        await _crawl.CrawlAsync();

        AsanaMappingView first = await Mapping.GetAsync(new AsanaMappingQuery(), Ct);
        AsanaMappingView second = await Mapping.GetAsync(new AsanaMappingQuery { ProjectPages = 2, UserPages = 2 }, Ct);
        AsanaMappingView ofLead = await Of(_lead).GetAsync(new AsanaMappingQuery(), Ct);

        Assert.Equal((AsanaMappingQuery.PAGE_SIZE, AsanaMappingQuery.PAGE_SIZE + 1, AsanaMappingQuery.PAGE_SIZE, AsanaMappingQuery.PAGE_SIZE + 1),
            (first.Projects.Count, first.ProjectCount, first.Users.Count, first.UserCount));
        Assert.Equal((AsanaMappingQuery.PAGE_SIZE + 1, AsanaMappingQuery.PAGE_SIZE + 1), (second.Projects.Count, second.Users.Count));
        Assert.Equal((AsanaMappingQuery.PAGE_SIZE, AsanaMappingQuery.PAGE_SIZE, 0), (ofLead.Projects.Count, ofLead.ProjectCount, ofLead.Users.Count));
        Assert.DoesNotContain(ofLead.Projects, row => row.ProjectName == "Project 000");
    }

    private static string Memberships(params (string Gid, bool IsActive, bool IsGuest)[] memberships) => new JsonObject
    {
        ["data"] = new JsonArray(memberships.Select(JsonNode (membership) => new JsonObject
        {
            ["user"] = new JsonObject { ["gid"] = membership.Gid },
            ["is_active"] = membership.IsActive,
            ["is_guest"] = membership.IsGuest,
        }).ToArray()),
    }.ToJsonString();

    private async Task<IReadOnlyList<AsanaUserRow>> UsersAsync() => (await Mapping.GetAsync(new AsanaMappingQuery(), Ct)).Users;

    private async Task<AsanaUserRow> UserAsync(string name) => (await UsersAsync()).Single(user => user.Name == name);

    private async Task CrawlOneAsync()
    {
        _crawl.Offer(("1001", "Spring release", "Art"));
        _crawl.Staff([("601", "Member", "member@alnoor.example")]);
        await _crawl.CrawlAsync();
    }

    private static long ProjectId(AsanaMappingView view, string name) => view.Projects.Single(row => row.ProjectName == name).ProjectId;

    private IAsanaMappingService Of(TestWorkspace.Member member) => _workspace.Server.Api<IAsanaMappingService>(member.Browser);

    /// <summary>How many rows each notice that rows await the sign-off of <paramref name="member" /> counts, fewest first.</summary>
    private async Task<IReadOnlyList<int>> AwaitingAsync(TestWorkspace.Member member)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.InboxItems.Where(item => item.RecipientId == member.Id && item.Kind == NoticeKind.MappingAwaitsSignOff).Select(item => item.MappingRows!.Value).OrderBy(rows => rows).ToListAsync(Ct);
    }

    /// <summary>The projects whose rows were sent back that <paramref name="member" /> was told of.</summary>
    private async Task<IReadOnlyList<string>> SentBackToAsync(TestWorkspace.Member member)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.InboxItems.Where(item => item.RecipientId == member.Id && item.Kind == NoticeKind.MappingSentBack).Select(item => item.AsanaProject!.Name).ToListAsync(Ct);
    }

    private async Task<IReadOnlyList<InboxItemView>> NoticesAsync(TestWorkspace.Member member, NoticeKind kind) =>
        (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == kind).ToList();
}
