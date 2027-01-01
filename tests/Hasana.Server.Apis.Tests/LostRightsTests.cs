using Hasana.Application.GitHub;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Changes whose caller loses the right to them while the change waits for a lock: Sara leads Studio, Lina leads Art below it, where Dina dispatches, Omar belongs to
///     no team and Noor is a workspace admin.
/// </summary>
public sealed class LostRightsTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string OTHER_WEBHOOK_SECRET = "the-secret-another-admin-typed";

    /// <summary>How long a refusal that waits for no lock may take.</summary>
    private static readonly TimeSpan REFUSAL_LIMIT = TimeSpan.FromSeconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly DeadlockCount _deadlocks = new();
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _dina = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _noor = null!;
    private long _studio;
    private long _art;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _workspace.Server.Intercept(_deadlocks);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", _studio);
        await _workspace.AddPersonToAsync("Sara Nasser", (_studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _dina = await _workspace.AddPersonToAsync("Dina Sabbagh", (_art, TeamRole.Dispatcher));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _noor = await _workspace.AddAdminAsync("Noor Al-Saud");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_change_of_a_team_by_someone_without_the_right_is_refused_without_waiting_for_a_lock()
    {
        (Refusal Refusal, Func<Task> Change)[] changes =
        [
            .. ChangesOfArt(_omar, await AddReviewTypeAsync()),
            (Refusal.TeamCreationNotAllowed, () => _omar.Teams.CreateTeamAsync(new NewTeamForm { Name = "Own team" }, Ct)),
            (Refusal.TeamMoveNotAllowed, () => _omar.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = _art }, Ct)),
        ];
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM teams FOR UPDATE", Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM people FOR UPDATE", Ct);

        foreach ((Refusal refusal, Func<Task> change) in changes)
            Assert.Equal(refusal, await TestWorkspace.OutcomeAsync(change).WaitAsync(REFUSAL_LIMIT, Ct));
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

    private static GitHubKeysForm Keys(string webhookSecret)
    {
        GitHubKeysForm form = GitHubTests.Keys();
        form.WebhookSecret = webhookSecret;
        return form;
    }

    /// <summary>The refusal of each change of Art and the change, made by <paramref name="person" />, who has no right to it; one removes the review type with <paramref name="reviewTypeId" />.</summary>
    private (Refusal Refusal, Func<Task> Change)[] ChangesOfArt(TestWorkspace.Member person, long reviewTypeId) =>
    [
        (Refusal.MembershipChangeNotAllowed, () => person.Teams.SetMemberAsync(Seat(person, TeamRole.Lead), Ct)),
        (Refusal.MembershipChangeNotAllowed, () => person.Teams.SetMemberAsync(Seat(_omar, TeamRole.Member), Ct)),
        (Refusal.MembershipChangeNotAllowed, () => person.Teams.RemoveMemberAsync(_art, _dina.Id, Ct)),
        (Refusal.TeamRenameNotAllowed, () => person.Teams.RenameTeamAsync(new TeamNameForm { TeamId = _art, Name = "Own team" }, Ct)),
        (Refusal.TeamPolicyChangeNotAllowed, () => person.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _art, IsLeadOnly = true, DispatcherIds = [_omar.Id] }, Ct)),
        (Refusal.TeamPolicyChangeNotAllowed, () => person.Teams.SaveReviewTypeAsync(Type("Own check"), Ct)),
        (Refusal.TeamPolicyChangeNotAllowed, () => person.Teams.RemoveReviewTypeAsync(_art, reviewTypeId, Ct)),
        (Refusal.TeamPolicyChangeNotAllowed, () => person.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = _art, Name = "Own kind", Carries = DeliverableCarries.File }, Ct)),
        (Refusal.TeamCreationNotAllowed, () => person.Teams.CreateTeamAsync(new NewTeamForm { Name = "Own team", ParentId = _art }, Ct)),
    ];

    /// <summary>Adds the review type "Rigging check" to Art and answers its id.</summary>
    private async Task<long> AddReviewTypeAsync()
    {
        await _lina.Teams.SaveReviewTypeAsync(Type("Rigging check"), Ct);
        return Assert.Single((await _lina.Teams.GetPoliciesAsync(_art, Ct)).ReviewTypes).Id;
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
}
