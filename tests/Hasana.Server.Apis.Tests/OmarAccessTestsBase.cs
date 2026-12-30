namespace Hasana.Server.Apis.Tests;

/// <summary>An install of its own where Huda is the only workspace admin and Omar signs in with a password.</summary>
public abstract class OmarAccessTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    protected const string NEW_PASSWORD = "a brand new passphrase";

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected TestWorkspace Workspace { get; private set; } = null!;

    private protected TestWorkspace.Member Omar { get; private set; } = null!;

    private protected HasanaSession Server => Workspace.Server;

    private protected TestWorkspace.Member Huda => Workspace.Admin;

    public async ValueTask InitializeAsync()
    {
        Workspace = await TestWorkspace.StartAloneAsync(postgres);
        Omar = await Workspace.AddPersonAsync("Omar Salem");
    }

    public async ValueTask DisposeAsync()
    {
        await Workspace.DisposeAsync();
        GC.SuppressFinalize(this);
    }
}
