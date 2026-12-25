namespace Hasana.Server.Apis.Tests;

/// <summary>Tests of a calendar with the Art team's people, on Monday 14 December 2026.</summary>
public abstract class ArtTeamCalendarTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    protected static readonly DateOnly TODAY = new(2026, 12, 14);
    protected static readonly DateOnly THURSDAY = new(2026, 12, 17);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Cast = await ArtTeamCast.StartAsync(postgres, TODAY);

    public async ValueTask DisposeAsync()
    {
        await Cast.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
