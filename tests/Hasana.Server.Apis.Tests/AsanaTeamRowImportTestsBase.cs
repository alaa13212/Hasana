using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Starts each test of what of the crawl goes to a team by a row of its own on a workspace with the teams Art and Games and three crawled projects without tasks: Spring release and Old site of
///     Art, and Lobby of Games.
/// </summary>
public abstract class AsanaTeamRowImportTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected TestWorkspace Workspace { get; private set; } = null!;

    private protected AsanaCrawlDriver Crawl { get; private set; } = null!;

    /// <summary>Lina Haddad, who leads the Art team.</summary>
    private protected TestWorkspace.Member Lead { get; private set; } = null!;

    /// <summary>The id of the Games team.</summary>
    private protected long Games { get; private set; }

    private protected IAsanaMappingService Mapping => Workspace.Server.Api<IAsanaMappingService>(Workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        (Workspace, Crawl, Lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        Games = await Workspace.CreateTeamAsync("Games");
        Crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"), ("1003", "Lobby", "Games"));
        foreach (string project in new[] { "1001", "1002", "1003" })
            Crawl.Fill(project, "[]");
    }

    public async ValueTask DisposeAsync() => await Workspace.DisposeAsync();

    private protected static ImportLoadForm Bulk() => new() { Kind = ImportLoadKind.Bulk };

    private protected async Task<ImportLoadForm> TrialAsync(string project) => new() { Kind = ImportLoadKind.Trial, ProjectIds = [await Crawl.ProjectIdAsync(project)] };

    private protected async Task LoadTrialAsync(ImportLoadForm form)
    {
        await Crawl.Load.StartAsync(form, Ct);
        Assert.Equal(ImportLoadState.Finished, (await Crawl.UntilLoadedAsync()).Load!.State);
    }

    /// <summary>Runs <paramref name="slice" /> while another change takes Lina out of her teams, which it waits for.</summary>
    private protected async Task RunAsLeadLeavesAsync(ImportSlice slice)
    {
        await using HasanaDbContext rival = Workspace.Server.OpenDatabase();
        Task loading = Task.CompletedTask;
        await rival.ChangeHoldingPersonAsync(Lead.Id, async () =>
        {
            await rival.TeamMemberships.Where(membership => membership.PersonId == Lead.Id).ExecuteDeleteAsync(Ct);
            loading = Crawl.RunAsync(slice);
            await Workspace.WaitForBlockedAsync(1);
        });
        await loading;
    }

    private protected async Task<long> TeamIdAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == name).Select(team => team.Id).SingleAsync(Ct);
    }

    private protected async Task IncludeOldSiteAsync(bool isIncluded) =>
        await Crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await Crawl.ProjectIdAsync("Old site"), IsIncluded = isIncluded }, Ct);
}
