namespace Hasana.Server.Apis.Tests;

/// <summary>Tests of how many queries a call sends, each on a workspace whose queries are counted.</summary>
public abstract class QueryCountTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected QueryCount Queries { get; } = new();

    private protected TestWorkspace Workspace { get; private set; } = null!;

    public async ValueTask InitializeAsync() => Workspace = await Queries.StartWorkspaceAsync(postgres);

    public async ValueTask DisposeAsync() => await Workspace.DisposeAsync();
}
