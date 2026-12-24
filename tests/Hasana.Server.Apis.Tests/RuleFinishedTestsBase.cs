namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of how Rules run on the cast with every background worker and an empty section, Finished.</summary>
public abstract class RuleFinishedTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected RuleCast Rules { get; private set; } = null!;

    /// <summary>The id of the section Finished.</summary>
    private protected long FinishedId { get; private set; }

    public async ValueTask InitializeAsync()
    {
        (Cast, Rules) = await RuleCast.StartWithWorkersAsync(postgres);
        FinishedId = await Rules.AddSectionAsync("Finished");
    }

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();
}
