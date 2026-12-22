namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of what an import makes of Asana's tasks on a workspace whose two crawled projects of the Art team, Spring release and Old site, hold no tasks yet.</summary>
public abstract class AsanaImportTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected const string SPRING = "Spring release";

    private protected const string OLD = "Old site";

    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected TestWorkspace Workspace { get; private set; } = null!;

    private protected AsanaCrawlDriver Crawl { get; private set; } = null!;

    /// <summary>Lina Haddad, who leads the Art team and is Asana's person 600.</summary>
    private protected TestWorkspace.Member Lead { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        (Workspace, Crawl, Lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        Crawl.Staff([("600", "Lina Haddad", Lead.Email)]);
        Crawl.Asana.Changed["status_updates/1001"] = """{"data":[]}""";
        Crawl.Fill("1001", "[]");
        Crawl.Fill("1002", "[]");
    }

    public async ValueTask DisposeAsync() => await Workspace.DisposeAsync();
}
