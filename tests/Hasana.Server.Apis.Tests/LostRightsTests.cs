using Hasana.Application.AccessRequests;
using Hasana.Application.GitHub;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Changes whose caller loses the right to them while the change waits for a lock: Sara leads Studio, Lina leads Art below it, where Dina dispatches, Omar belongs to
///     no team and Noor is a workspace admin.
/// </summary>
public sealed class LostRightsTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>The advisory lock a change of the GitHub connection holds.</summary>
    private const long GITHUB_CONNECTION_LOCK_KEY = 0x48_41_53_41_4E_47;

    private const string OTHER_WEBHOOK_SECRET = "the-secret-another-admin-typed";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DeadlockCount _deadlocks = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _dina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _noor = null!;
    private long _studio;
    private long _art;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.ConfigureTestServices(services => services.ConfigureDbContext<HasanaDbContext>(options => options.AddInterceptors(_deadlocks)));
        });
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Sabbagh", (_art, TeamRole.Dispatcher));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _noor = await _workspace.AddAdminAsync("Noor Al-Saud");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(AccessItemKind.Project)]
    [InlineData(AccessItemKind.Portfolio)]
    [InlineData(AccessItemKind.Goal)]
    public async Task A_lead_removed_while_their_answer_to_an_Access_request_waits_answers_nothing(AccessItemKind kind)
    {
        AccessItem item = await RequestHiddenAsync(kind);
        InboxItemView asked = Assert.Single(await _workspace.Server.Api<IInboxService>(_lina.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct), told => told.Kind == NoticeKind.AccessRequested);
        IAccessRequestService requests = _workspace.Server.Api<IAccessRequestService>(_lina.Browser);
        FormattableString held = kind switch
        {
            AccessItemKind.Project => $"SELECT 1 FROM projects WHERE id = {item.Id} FOR UPDATE",
            AccessItemKind.Portfolio => $"SELECT 1 FROM portfolios WHERE id = {item.Id} FOR UPDATE",
            _ => $"SELECT 1 FROM goals WHERE id = {item.Id} FOR UPDATE",
        };

        Assert.Equal(Refusal.UnknownAccessRequest, await OutcomeAfterAsync(Leaving(held, (_art, _lina)), () => requests.GrantAsync(asked.AccessRequest!.Id, Ct)));
        await _workspace.Admin.Teams.SetMemberAsync(Seat(_lina, TeamRole.Lead), Ct);
        Assert.Equal(Refusal.UnknownAccessRequest, await OutcomeAfterAsync(Leaving(held, (_art, _lina)), () => requests.DeclineAsync(new AccessDeclineForm { RequestId = asked.AccessRequest!.Id }, Ct)));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(AccessRequestState.Open, (await db.AccessRequests.SingleAsync(Ct)).State);
        Assert.Equal(0, await db.ProjectMembers.CountAsync(member => member.PersonId == _omar.Id, Ct) + await db.PortfolioMembers.CountAsync(member => member.PersonId == _omar.Id, Ct)
                                                                                                    + await db.GoalMembers.CountAsync(member => member.PersonId == _omar.Id, Ct));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_lead_of_the_team_or_one_above_removed_while_their_change_of_it_waits_changes_nothing(bool isLeadAbove)
    {
        (TestWorkspace.Member lead, long led) = isLeadAbove ? (_sara, _studio) : (_lina, _art);
        await _lina.Teams.SaveReviewTypeAsync(Type("Rigging check"), Ct);
        long type = Assert.Single((await _lina.Teams.GetPoliciesAsync(_art, Ct)).ReviewTypes).Id;
        (Refusal Refusal, Func<Task> Change)[] changes =
        [
            (Refusal.MembershipChangeNotAllowed, () => lead.Teams.SetMemberAsync(Seat(lead, TeamRole.Lead), Ct)),
            (Refusal.MembershipChangeNotAllowed, () => lead.Teams.SetMemberAsync(Seat(_omar, TeamRole.Member), Ct)),
            (Refusal.MembershipChangeNotAllowed, () => lead.Teams.RemoveMemberAsync(_art, _dina.Id, Ct)),
            (Refusal.TeamPolicyChangeNotAllowed, () => lead.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _art, IsLeadOnly = true, DispatcherIds = [_omar.Id] }, Ct)),
            (Refusal.TeamPolicyChangeNotAllowed, () => lead.Teams.SaveReviewTypeAsync(Type("Own check"), Ct)),
            (Refusal.TeamPolicyChangeNotAllowed, () => lead.Teams.RemoveReviewTypeAsync(_art, type, Ct)),
            (Refusal.TeamPolicyChangeNotAllowed, () => lead.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = _art, Name = "Own kind", Carries = DeliverableCarries.File }, Ct)),
            (Refusal.TeamCreationNotAllowed, () => lead.Teams.CreateTeamAsync(new NewTeamForm { Name = "Own team", ParentId = _art }, Ct)),
        ];

        foreach ((Refusal refusal, Func<Task> change) in changes)
        {
            Assert.Equal(refusal, await OutcomeAfterAsync(Leaving(PersonHeld(lead), (led, lead)), change));
            await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = led, PersonId = lead.Id, Role = TeamRole.Lead }, Ct);
        }

        TeamPolicies policies = await _lina.Teams.GetPoliciesAsync(_art, Ct);
        Assert.Equal([_dina.Id], policies.Dispatchers.Select(member => member.PersonId));
        Assert.Equal((false, "Rigging check"), (policies.IsLeadOnly, Assert.Single(policies.ReviewTypes).Name));
        Assert.DoesNotContain(policies.DeliverableKinds, kind => kind.Name == "Own kind");
        Assert.Equal(new[] { _lina.Id, _dina.Id }.Order(), (await _lina.Teams.GetMembersAsync(_art, Ct)).Select(member => member.PersonId).Order());
        Assert.DoesNotContain((await _lina.Teams.GetTeamsAsync(Ct)).Teams, team => team.Name == "Own team");
    }

    [Fact]
    public async Task An_admin_deactivated_while_their_new_top_team_waits_creates_none()
    {
        Assert.Equal(Refusal.TeamCreationNotAllowed, await OutcomeAfterAsync(Deactivating(PersonHeld(_noor)), () => _noor.Teams.CreateTeamAsync(new NewTeamForm { Name = "Own team" }, Ct)));

        Assert.DoesNotContain((await _lina.Teams.GetTeamsAsync(Ct)).Teams, team => team.Name == "Own team");
    }

    [Fact]
    public async Task An_admin_deactivated_while_they_deactivate_someone_leaves_them_active()
    {
        IPersonService people = _workspace.Server.Api<IPersonService>(_noor.Browser);

        Assert.Equal(Refusal.NotWorkspaceAdmin, await OutcomeAfterAsync(Deactivating(PersonHeld(_noor)), () => people.DeactivateAsync(_workspace.Admin.Id, Ct)));

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Null(await db.People.Where(person => person.Id == _workspace.Admin.Id).Select(person => person.DeactivatedAt).SingleAsync(Ct));
    }

    [Fact]
    public async Task Members_changed_while_the_Team_source_switches_to_the_providers_groups_stay_as_they_were()
    {
        Func<Task>[] changes =
        [
            () => _lina.Teams.SetMemberAsync(Seat(_omar, TeamRole.Member), Ct),
            () => _lina.Teams.RemoveMemberAsync(_art, _dina.Id, Ct),
            () => _lina.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _art, DispatcherIds = [_omar.Id] }, Ct),
        ];

        foreach (Func<Task> change in changes)
        {
            Assert.Equal(Refusal.MembershipsFollowProvider, await OutcomeAfterAsync(new RivalChange($"SELECT 1 FROM organisations FOR UPDATE", db => SetSourceAsync(db, TeamSource.ProviderGroups)), change));
            await using HasanaDbContext db = _workspace.OpenDatabase();
            await SetSourceAsync(db, TeamSource.Hasana);
        }

        Assert.Equal([(_lina.Id, TeamRole.Lead), (_dina.Id, TeamRole.Dispatcher)], (await _lina.Teams.GetMembersAsync(_art, Ct)).Select(member => (member.PersonId, member.Role)));
    }

    [Fact]
    public async Task An_admin_deactivated_while_their_change_of_the_GitHub_connection_waits_changes_nothing()
    {
        await GitHub(_workspace.Admin).SaveKeysAsync(Keys(FakeGitHub.WEBHOOK_SECRET), Ct);
        GitHubManifestAnswer answer = await ManifestAnswerAsync(_noor);
        string kept = await HeldSecretAsync();
        Func<Task>[] changes =
        [
            () => GitHub(_noor).SaveKeysAsync(Keys(OTHER_WEBHOOK_SECRET), Ct),
            () => GitHub(_noor).CompleteManifestAsync(answer, Ct),
            () => GitHub(_noor).DisconnectAsync(Ct),
        ];

        foreach (Func<Task> change in changes)
        {
            Assert.Equal(Refusal.NotWorkspaceAdmin, await OutcomeAfterAsync(Deactivating($"SELECT pg_advisory_xact_lock({GITHUB_CONNECTION_LOCK_KEY})"), change));
            await using HasanaDbContext db = _workspace.OpenDatabase();
            await SetDeactivatedAsync(db, null);
        }

        Assert.Equal(kept, await HeldSecretAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_GitHub_connection_removed_or_replaced_while_GitHub_answers_is_not_written_over(bool isByManifest)
    {
        await GitHub(_workspace.Admin).SaveKeysAsync(Keys(FakeGitHub.WEBHOOK_SECRET), Ct);
        GitHubManifestAnswer answer = await ManifestAnswerAsync(_noor);
        Func<Task> connect = isByManifest ? () => GitHub(_noor).CompleteManifestAsync(answer, Ct) : () => GitHub(_noor).SaveKeysAsync(Keys(FakeGitHub.WEBHOOK_SECRET), Ct);

        MeanwhileOnce(() => GitHub(_workspace.Admin).SaveKeysAsync(Keys(OTHER_WEBHOOK_SECRET), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubConnectionChanged, connect);
        string replaced = await HeldSecretAsync();
        MeanwhileOnce(() => GitHub(_workspace.Admin).DisconnectAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubConnectionChanged, connect);
        GitHubSettings removed = await GitHub(_workspace.Admin).GetSettingsAsync(Ct);
        await connect();

        Assert.Null(removed.App);
        Assert.NotEqual(replaced, await HeldSecretAsync());
    }

    [Fact]
    public async Task Two_people_changing_each_other_at_once_never_deadlock()
    {
        await QueuedForAsync(_lina,
            () => _lina.Teams.SetMemberAsync(Seat(_sara, TeamRole.Member), Ct),
            () => _sara.Teams.SetMemberAsync(new MembershipForm { TeamId = _studio, PersonId = _lina.Id, Role = TeamRole.Member }, Ct));
        await QueuedForAsync(_noor,
            () => _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_noor.Id, Ct),
            () => TestWorkspace.OutcomeAsync(() => _noor.Teams.SetMemberAsync(Seat(_workspace.Admin, TeamRole.Member), Ct)));

        Assert.Equal(0, _deadlocks.Count);
    }

    private static FormattableString PersonHeld(TestWorkspace.Member person) => $"SELECT 1 FROM people WHERE id = {person.Id} FOR UPDATE";

    private static GitHubKeysForm Keys(string webhookSecret)
    {
        GitHubKeysForm form = GitHubTests.Keys();
        form.WebhookSecret = webhookSecret;
        return form;
    }

    private static Task SetSourceAsync(HasanaDbContext db, TeamSource source) =>
        db.Organisations.ExecuteUpdateAsync(setters => setters.SetProperty(organisation => organisation.TeamSource, source), Ct);

    /// <summary>A rival change that takes a person out of a team.</summary>
    private static RivalChange Leaving(FormattableString holding, (long TeamId, TestWorkspace.Member Person) seat) => new(holding,
        db => db.TeamMemberships.Where(membership => membership.TeamId == seat.TeamId && membership.PersonId == seat.Person.Id).ExecuteDeleteAsync(Ct));

    /// <summary>A rival change that deactivates Noor.</summary>
    private RivalChange Deactivating(FormattableString holding) => new(holding, db => SetDeactivatedAsync(db, HasanaServer.START));

    private Task SetDeactivatedAsync(HasanaDbContext db, DateTimeOffset? at) =>
        db.People.Where(person => person.Id == _noor.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, at), Ct);

    /// <summary>What <paramref name="change" /> is refused for when <paramref name="rival" /> goes first; null when it was accepted.</summary>
    private async Task<Refusal?> OutcomeAfterAsync(RivalChange rival, Func<Task> change)
    {
        Refusal? outcome = null;
        await rival.GoFirstAsync(_workspace.Server, async () => outcome = await TestWorkspace.OutcomeAsync(change));
        return outcome;
    }

    /// <summary>Starts <paramref name="changes" /> one after another, each once the one before waits, while another transaction holds <paramref name="person" />.</summary>
    private async Task QueuedForAsync(TestWorkspace.Member person, params Func<Task>[] changes)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync(PersonHeld(person), Ct);
        List<Task> running = new();
        foreach (Func<Task> change in changes)
        {
            running.Add(change());
            await _workspace.WaitForBlockedAsync(running.Count);
        }

        await held.CommitAsync(Ct);
        await Task.WhenAll(running);
    }

    private MembershipForm Seat(TestWorkspace.Member person, TeamRole role) => new() { TeamId = _art, PersonId = person.Id, Role = role };

    private ReviewTypeForm Type(string name) => new() { TeamId = _art, Kind = ReviewKind.WorkReview, Name = name };

    private IGitHubService GitHub(TestWorkspace.Member admin) => _workspace.Server.Api<IGitHubService>(admin.Browser);

    /// <summary>Has <paramref name="change" /> happen while Hasana next waits for GitHub to name an app.</summary>
    private void MeanwhileOnce(Func<Task> change) => _workspace.Server.GitHub.WhileAppIsRead = () =>
    {
        _workspace.Server.GitHub.WhileAppIsRead = null;
        return change();
    };

    private async Task<GitHubManifestAnswer> ManifestAnswerAsync(TestWorkspace.Member admin)
    {
        GitHubManifest manifest = await GitHub(admin).StartManifestAsync(new GitHubManifestForm(), Ct);
        return new GitHubManifestAnswer { Code = FakeGitHub.MANIFEST_CODE, State = Uri.UnescapeDataString(manifest.PostAddress.Split("state=")[1]) };
    }

    /// <summary>The webhook secret of the connection as stored, which every save of it changes.</summary>
    private async Task<string> HeldSecretAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.GitHubConnections.Select(connection => connection.WebhookSecret).SingleAsync(Ct);
    }

    /// <summary>Has Omar ask Art for access to a new Private item of <paramref name="kind" /> that a Public portfolio or goal lists.</summary>
    private async Task<AccessItem> RequestHiddenAsync(AccessItemKind kind)
    {
        IPortfolioService portfolios = _workspace.Server.Api<IPortfolioService>(_lina.Browser);
        IGoalService goals = _workspace.Server.Api<IGoalService>(_lina.Browser);
        long id;
        if (kind == AccessItemKind.Goal)
        {
            GoalPeriod year = new GoalYear(new DateOnly(2027, 1, 1)).PeriodOf(GoalPeriodKind.Year, 1);
            long listing = await goals.CreateGoalAsync(new NewGoalForm { Name = "Growth", TeamId = _art, Period = year }, Ct);
            id = await goals.CreateGoalAsync(new NewGoalForm { Name = "Runway", TeamId = _art, Period = year, Visibility = ItemVisibility.Private }, Ct);
            await _workspace.Server.Api<IGoalConnectionService>(_lina.Browser).ConnectAsync(new GoalItemForm { GoalId = listing, Kind = GoalItemKind.Goal, ItemId = id }, Ct);
        }
        else
        {
            long listing = await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _art }, Ct);
            id = kind == AccessItemKind.Project
                ? await _lina.CreateProjectAsync("Zeppelin", (_art, ItemVisibility.Private))
                : await portfolios.CreatePortfolioAsync(new NewPortfolioForm { Name = "Board", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
            await portfolios.ChangeItemsAsync(kind == AccessItemKind.Project
                ? new PortfolioItemsForm { PortfolioId = listing, AddedProjectIds = [id] }
                : new PortfolioItemsForm { PortfolioId = listing, AddedPortfolioIds = [id] }, Ct);
        }

        await _workspace.Server.Api<IAccessRequestService>(_omar.Browser).RequestAsync(new AccessRequestForm { Kind = kind, ItemId = id }, Ct);
        return new AccessItem(kind, id);
    }
}
