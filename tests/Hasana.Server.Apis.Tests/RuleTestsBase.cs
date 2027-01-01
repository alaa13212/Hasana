namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of Rules with the cast; no Rule runs until the test lets it.</summary>
public abstract class RuleTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected RuleCast Rules { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Cast = await StartAsync(postgres);
        Rules = new RuleCast(Cast);
    }

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    /// <summary>Starts the cast on a server.</summary>
    private protected virtual Task<ArtTeamCast> StartAsync(PostgresContainer container) => ArtTeamCast.StartAsync(container);
}
