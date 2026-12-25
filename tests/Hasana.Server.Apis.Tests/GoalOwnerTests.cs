using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who may own a goal of Art, under Studio, or of the Organisation, and what leaving that group does; Lina leads Art, Mona is a member of it, Sami dispatches Studio, Huda is a guest of Art and Omar belongs to no team.</summary>
public sealed class GoalOwnerTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;
    private long _art;
    private long _artGoal;
    private long _organisationGoal;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_studio, TeamRole.Dispatcher));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        GoalPeriod period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);
        _artGoal = await Goals(_lina).CreateGoalAsync(new NewGoalForm { Name = "Double installs", TeamId = _art, Period = period }, Ct);
        _organisationGoal = await Goals(_workspace.Admin).CreateGoalAsync(new NewGoalForm { Name = "Enter Egypt", Period = period }, Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_works_on_the_teams_projects_may_own_its_goal_and_others_are_refused()
    {
        IReadOnlyList<PersonSummary> candidates = await Goals(_mona).GetOwnerCandidatesAsync(_artGoal, Ct);

        Assert.Equal([_lina.Id, _mona.Id, _sami.Id], candidates.Select(person => person.Id));
        foreach (TestWorkspace.Member other in new[] { _huda, _omar, _workspace.Admin })
            await TestWorkspace.AssertRefusedAsync(Refusal.GoalOwnerNotEligible, () => NameAsync(_lina, (_artGoal, other.Id)));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => NameAsync(_lina, (_artGoal, TestWorkspace.UNKNOWN_ID)));
    }

    [Fact]
    public async Task Any_active_member_lead_Dispatcher_or_admin_may_own_an_Organisation_goal_and_a_guest_or_teamless_person_may_not()
    {
        long[] candidates = (await Goals(_workspace.Admin).GetOwnerCandidatesAsync(_organisationGoal, Ct)).Select(person => person.Id).ToArray();

        Assert.Empty(new[] { _lina.Id, _mona.Id, _sami.Id, _workspace.Admin.Id }.Except(candidates));
        Assert.Empty(new[] { _huda.Id, _omar.Id }.Intersect(candidates));
        await NameAsync(_workspace.Admin, (_organisationGoal, _mona.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalOwnerNotEligible, () => NameAsync(_workspace.Admin, (_organisationGoal, _huda.Id)));
        await TestWorkspace.AssertRefusedAsync(Refusal.GoalOwnerNotEligible, () => NameAsync(_workspace.Admin, (_organisationGoal, _omar.Id)));
        Assert.Equal(_mona.Id, await OwnerAsync(_organisationGoal));
    }

    [Fact]
    public async Task Someone_named_by_another_is_told_in_Activity_and_someone_who_names_themselves_is_not()
    {
        await NameAsync(_lina, (_artGoal, _mona.Id));
        await NameAsync(_sami, (_artGoal, _sami.Id));

        InboxItemView told = Assert.Single(await _workspace.Server.Api<IInboxService>(_mona.Browser).GetItemsAsync(InboxQueue.Activity, Ct));
        Assert.Equal((NoticeKind.NamedGoalOwner, (long?)_artGoal), (told.Kind, told.GoalId));
        Assert.Equal("Lina Farouk named you the owner of the goal \u2068Double installs\u2069", told.Text.Replace("\u2068Lina Farouk\u2069", "Lina Farouk"));
        Assert.Equal((0, 0), (await _workspace.ToldAsync(_sami, NoticeKind.NamedGoalOwner), await _workspace.ToldAsync(_lina, NoticeKind.NamedGoalOwner)));
    }

    [Fact]
    public async Task An_owner_who_leaves_the_team_is_cleared_as_done_by_Hasana()
    {
        await NameAsync(_lina, (_artGoal, _mona.Id));

        await _lina.Teams.RemoveMemberAsync(_art, _mona.Id, Ct);

        await AssertClearedByHasanaAsync(_artGoal, _mona);
    }

    [Fact]
    public async Task An_owner_made_a_guest_or_who_stops_dispatching_above_is_cleared()
    {
        long byMona = _artGoal;
        await NameAsync(_lina, (byMona, _mona.Id));
        await NameAsync(_workspace.Admin, (_organisationGoal, _sami.Id));
        long bySami = await Goals(_lina).CreateGoalAsync(new NewGoalForm { Name = "Triage daily", TeamId = _art, Period = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 1)) }, Ct);
        await NameAsync(_lina, (bySami, _sami.Id));

        await _lina.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _mona.Id, Role = TeamRole.Guest }, Ct);
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _sami.Id, Role = TeamRole.Member }, Ct);

        await AssertClearedByHasanaAsync(byMona, _mona);
        await AssertClearedByHasanaAsync(bySami, _sami);
        Assert.Equal(_sami.Id, await OwnerAsync(_organisationGoal));
    }

    [Fact]
    public async Task An_owner_who_is_deactivated_is_cleared_from_every_goal()
    {
        await NameAsync(_lina, (_artGoal, _mona.Id));
        await NameAsync(_workspace.Admin, (_organisationGoal, _mona.Id));

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_mona.Id, Ct);

        await AssertClearedByHasanaAsync(_artGoal, _mona);
        await AssertClearedByHasanaAsync(_organisationGoal, _mona);
    }

    [Fact]
    public async Task An_Organisation_goals_owner_who_leaves_their_last_team_is_cleared()
    {
        await NameAsync(_workspace.Admin, (_organisationGoal, _mona.Id));

        await _lina.Teams.RemoveMemberAsync(_art, _mona.Id, Ct);

        await AssertClearedByHasanaAsync(_organisationGoal, _mona);
    }

    [Fact]
    public async Task An_Organisation_goals_owner_is_cleared_once_they_are_a_guest_everywhere()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);
        await NameAsync(_workspace.Admin, (_organisationGoal, _mona.Id));

        await _lina.Teams.SetMemberAsync(new MembershipForm { TeamId = _art, PersonId = _mona.Id, Role = TeamRole.Guest }, Ct);
        Assert.Equal(_mona.Id, await OwnerAsync(_organisationGoal));
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _mona.Id, Role = TeamRole.Guest }, Ct);

        await AssertClearedByHasanaAsync(_organisationGoal, _mona);
    }

    [Fact]
    public async Task An_owner_whose_rights_came_from_a_team_the_goals_team_moved_from_under_is_cleared()
    {
        await NameAsync(_lina, (_artGoal, _sami.Id));
        long elsewhere = await _workspace.CreateTeamAsync("Elsewhere");

        await _workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = _art, ParentId = elsewhere }, Ct);

        await AssertClearedByHasanaAsync(_artGoal, _sami);
    }

    [Fact]
    public async Task An_owner_who_leaves_one_team_and_still_works_for_the_goals_team_or_in_another_stays()
    {
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);
        await NameAsync(_lina, (_artGoal, _mona.Id));
        await NameAsync(_workspace.Admin, (_organisationGoal, _mona.Id));

        await _workspace.Admin.Teams.RemoveMemberAsync(_studio, _mona.Id, Ct);

        Assert.Equal((_mona.Id, _mona.Id), (await OwnerAsync(_artGoal), await OwnerAsync(_organisationGoal)));
    }

    [Fact]
    public async Task Someone_named_as_they_leave_never_stays_owner()
    {
        await _workspace.WhileHeldAsync($"SELECT 1 FROM people WHERE id = {_mona.Id} FOR UPDATE",
            () => _lina.Teams.RemoveMemberAsync(_art, _mona.Id, Ct),
            () => TestWorkspace.OutcomeAsync(() => NameAsync(_sami, (_artGoal, _mona.Id))));

        Assert.NotEqual(_mona.Id, await OwnerAsync(_artGoal));
    }

    [Fact]
    public async Task Someone_named_as_the_goals_team_moves_away_from_them_never_stays_owner()
    {
        long elsewhere = await _workspace.CreateTeamAsync("Elsewhere");

        await _workspace.WhileHeldAsync($"SELECT 1 FROM goals WHERE id = {_artGoal} FOR UPDATE",
            () => _workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = _art, ParentId = elsewhere }, Ct),
            () => TestWorkspace.OutcomeAsync(() => NameAsync(_lina, (_artGoal, _sami.Id))));

        Assert.NotEqual(_sami.Id, await OwnerAsync(_artGoal));
    }

    [Fact]
    public async Task A_lead_deactivated_as_they_make_a_goal_makes_none()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Lina Farouk", (art, TeamRole.Lead));
        IGoalService goals = workspace.Server.Api<IGoalService>(lead.Browser);
        NewGoalForm form = new() { Name = "Double installs", TeamId = art, Period = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1) };
        await using HasanaDbContext db = workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {lead.Id} FOR UPDATE", Ct);

        Task leaving = workspace.Server.Api<IPersonService>(workspace.Admin.Browser).DeactivateAsync(lead.Id, Ct);
        await workspace.WaitForBlockedAsync(1);
        Task<Refusal?> making = TestWorkspace.OutcomeAsync(() => goals.CreateGoalAsync(form, Ct));
        await workspace.WaitForBlockedAsync(2);
        await held.CommitAsync(Ct);
        await leaving;

        Assert.Equal(Refusal.UnknownPerson, await making);
        Assert.Empty((await workspace.Server.Api<IGoalService>(workspace.Admin.Browser).GetGoalsAsync(new GoalsQuery { Scope = GoalScope.Team, TeamId = art }, Ct)).Goals);
    }

    private async Task AssertClearedByHasanaAsync(long goal, TestWorkspace.Member owner)
    {
        GoalDetail detail = await Goals(_lina).GetGoalAsync(goal, Ct);
        GoalActivityView entry = detail.LatestActivity[0];
        Assert.Null(detail.Owner);
        Assert.Equal((GoalActivityKind.OwnerChanged, ActorKind.Hasana, owner.Id, null), (entry.Kind, entry.Actor.Kind, entry.FromOwner?.Id, entry.ToOwner));
    }

    private async Task<long?> OwnerAsync(long goal) => (await Goals(_lina).GetGoalAsync(goal, Ct)).Owner?.Id;

    private Task NameAsync(TestWorkspace.Member by, (long GoalId, long PersonId) named) =>
        Goals(by).SetOwnerAsync(new GoalOwnerForm { GoalId = named.GoalId, PersonId = named.PersonId }, Ct);

    private IGoalService Goals(TestWorkspace.Member member) => _workspace.Server.Api<IGoalService>(member.Browser);
}
