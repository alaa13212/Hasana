namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of what an action of a Rule does with the cast on a server that runs every background worker.</summary>
public abstract class RuleActionTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected RuleCast Rules { get; private set; } = null!;

    public async ValueTask InitializeAsync() => (Cast, Rules) = await RuleCast.StartWithWorkersAsync(postgres);

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    /// <summary>Has Mona add a task to the project and lets the Rules run.</summary>
    private protected async Task<long> AddAsync(string name)
    {
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, name);
        await Rules.RunAsync();
        return task;
    }
}
