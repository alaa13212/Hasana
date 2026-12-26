namespace Hasana.Server.Apis.Tests;

/// <summary>Tests of what tells of work done, with the Art team's people and the server's own workers, from Monday 14 December 2026 on.</summary>
public abstract class ArtTeamWorkTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    protected static readonly DateOnly MONDAY = new(2026, 12, 14);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Cast = await ArtTeamCast.StartWithWorkersAsync(postgres);
        Cast.MoveTo(MONDAY);
    }

    public async ValueTask DisposeAsync()
    {
        await Cast.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
