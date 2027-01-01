using Hasana.Application.Import;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;

namespace Hasana.Server.Apis.Tests;

/// <summary>The load of the Raw crawl into Hasana: a trial that can be removed and the one bulk import.</summary>
public sealed class AsanaLoadTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    public async ValueTask InitializeAsync() => (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Only_a_workspace_admin_loads_stops_or_removes()
    {
        IImportLoadService lead = _workspace.Server.Api<IImportLoadService>(_lead.Browser);
        Func<Task>[] calls =
        [
            () => lead.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [1] }, Ct),
            () => lead.StopAsync(Ct),
            () => lead.RemoveTrialAsync(Ct),
        ];

        foreach (Func<Task> call in calls)
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, call);
    }

    [Fact]
    public async Task A_load_waits_for_a_finished_crawl()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaNotReady, () => _crawl.Load.StartAsync(Trial(1), Ct));
        await _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.CrawlNotFinished, () => _crawl.Load.StartAsync(Trial(1), Ct));
    }

    private static ImportLoadForm Trial(long project) => new() { Kind = ImportLoadKind.Trial, ProjectIds = [project] };
}
