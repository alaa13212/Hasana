namespace Hasana.Server.Apis.Tests;

/// <summary>Tests that each start on a <see cref="ReorganisationCast" /> with a database of its own.</summary>
public abstract class ReorganisationTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ReorganisationCast Cast { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Cast = await ReorganisationCast.StartIsolatedAsync(postgres);

    public async ValueTask DisposeAsync() => await Cast.DisposeAsync();
}
