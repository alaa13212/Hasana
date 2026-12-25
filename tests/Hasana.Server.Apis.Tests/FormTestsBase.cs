namespace Hasana.Server.Apis.Tests;

/// <summary>Tests of Forms that each start on an <see cref="ArtTeamCast" /> of their own.</summary>
public abstract class FormTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The database container, for a test that starts a workspace of its own.</summary>
    private protected PostgresContainer Postgres { get; } = postgres;

    private protected ArtTeamCast Cast { get; private set; } = null!;

    private protected FormCast Forms { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Use(await StartCastAsync());

    public virtual async ValueTask DisposeAsync() => await Cast.DisposeAsync();

    /// <summary>Starts the cast every test begins with.</summary>
    private protected virtual Task<ArtTeamCast> StartCastAsync() => ArtTeamCast.StartAsync(Postgres);

    private protected void Use(ArtTeamCast cast)
    {
        Cast = cast;
        Forms = new FormCast(cast);
    }
}
