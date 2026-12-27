namespace Hasana.Server.Apis.Tests;

/// <summary>Works in a workspace of its own with the people of <see cref="StudioCast" />.</summary>
public abstract class StudioTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected StudioCast Cast { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Cast = await StudioCast.StartAsync(postgres);

    public async ValueTask DisposeAsync()
    {
        await Cast.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
