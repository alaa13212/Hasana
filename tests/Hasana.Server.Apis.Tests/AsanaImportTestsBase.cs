using Hasana.Application.Import;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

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

    private protected static string GidOf(string project) => project == SPRING ? "1001" : "1002";

    /// <summary>Has the next crawl take the Old site project or leave it out.</summary>
    private protected async Task IncludeOldSiteAsync(bool isIncluded) =>
        await Crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await Crawl.ProjectIdAsync(OLD), IsIncluded = isIncluded }, Ct);

    /// <summary>Runs the slice the load is at while another change holds the task <paramref name="gid" />, and kills it once it waits for that task.</summary>
    private protected async Task KillOnceBlockedAsync(long load, string gid)
    {
        await using HasanaDbContext rival = Workspace.Server.OpenDatabase();
        await using IDbContextTransaction holding = await rival.Database.BeginTransactionAsync(Ct);
        await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE asana_gid = {gid} FOR UPDATE", Ct);
        using CancellationTokenSource kill = new();
        Task running = Crawl.RunSliceAsync(load, kill.Token);
        await Workspace.Server.WaitForBlockedByAsync(rival);
        await kill.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
    }
}
