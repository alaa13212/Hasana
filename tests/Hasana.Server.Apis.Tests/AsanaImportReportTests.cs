using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Import report each load leaves: who reads it, which load it is of and when it goes.</summary>
public sealed class AsanaImportReportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _crawl.Asana.Changed["status_updates/1001"] = """{"data":[]}""";
        _crawl.Describe("1001", """{"due_on":"2027-01-31"}""");
        _crawl.Describe("1002", """{"due_on":"2025-01-31"}""");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Only_a_workspace_admin_reads_the_report_and_it_is_empty_before_any_load()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _workspace.Server.Api<IImportLoadService>(_lead.Browser).GetReportAsync(new ImportReportQuery(), Ct));

        ImportReportView before = await ReportAsync();
        Assert.Null(before.Load);
        Assert.Equal((0, 0, 0), (before.Loads.Count, before.Entries.Count, before.Count));
    }

    [Fact]
    public async Task The_report_of_a_trial_goes_with_the_trial()
    {
        await CrawlAsBacklogsAsync("Spring release", "Old site");
        await StartAsync(ImportLoadKind.Trial, "Spring release");
        await _crawl.UntilLoadedAsync();

        ImportReportView report = await ReportAsync();
        Assert.Equal((ImportLoadKind.Trial, null), (report.Load!.Kind, report.Load.ProjectName));
        Assert.Equal(["Spring release"], report.Entries.Select(entry => entry.SourceName));

        await _crawl.Load.RemoveTrialAsync(Ct);

        Assert.Null((await ReportAsync()).Load);
        await AssertNoEntriesAsync();
    }

    [Fact]
    public async Task A_load_that_is_stopped_or_fails_leaves_no_report()
    {
        await CrawlAsBacklogsAsync("Spring release", "Old site");
        _workspace.Server.Files.IsFailing = true;
        await StartAsync(ImportLoadKind.Trial, "Spring release");
        Assert.Equal(ImportLoadState.Failed, (await _crawl.UntilLoadedAsync()).Load!.State);
        Assert.Null((await ReportAsync()).Load);
        await AssertNoEntriesAsync();

        _workspace.Server.Files.IsFailing = false;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            _workspace.Server.Files.SilentKey = await db.RawItems.Where(item => item.Kind == RawItemKind.Tasks && item.Project!.Gid == "1001").Select(item => item.StorageKey).SingleAsync(Ct);

        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await UntilEntriesAsync();
        await _crawl.Load.StopAsync(Ct);
        Assert.Equal(ImportLoadState.Stopped, (await _crawl.Import.GetAsync(Ct)).Load!.State);
        Assert.Null((await ReportAsync()).Load);
        await AssertNoEntriesAsync();
    }

    [Fact]
    public async Task The_bulk_import_and_each_later_import_leave_a_report_of_their_own_that_outlives_the_import()
    {
        await _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await _crawl.CrawlAgainAsync();
        await ChooseBacklogAsync("Spring release");
        await _crawl.LoadEverythingAsync();
        long bulk = (await ReportAsync()).Load!.Id;
        await IncludeOldSiteAsync(isIncluded: true);
        await _crawl.CrawlAgainAsync();
        await ChooseBacklogAsync("Old site");
        await StartAsync(ImportLoadKind.Project, "Old site");
        await _crawl.UntilLoadedAsync();
        await _crawl.Import.CloseImportAsync(Ct);

        ImportReportView latest = await ReportAsync();
        ImportReportView first = await ReportAsync(bulk);

        Assert.Equal([(ImportLoadKind.Project, "Old site"), (ImportLoadKind.Bulk, null)], latest.Loads.Select(load => (load.Kind, load.ProjectName)));
        Assert.Equal(latest.Loads[0], latest.Load);
        Assert.Equal(["Old site"], latest.Entries.Select(entry => entry.SourceName));
        Assert.Equal(bulk, first.Load!.Id);
        Assert.Equal(["Spring release"], first.Entries.Select(entry => entry.SourceName));
        Assert.Equal(latest.Load, (await ReportAsync(999_999)).Load);
    }

    [Fact]
    public async Task A_task_already_in_Hasana_is_not_reported_again_by_the_second_project_that_lists_it()
    {
        const string SHARED = """{"data":[{"gid":"2100","name":"Alpha","resource_subtype":"milestone","num_subtasks":0}]}""";
        _crawl.Asana.Changed["projects/1001/tasks"] = SHARED;
        _crawl.Asana.Changed["projects/1002/tasks"] = SHARED;
        await CrawlAsBacklogsAsync("Spring release", "Old site");

        await _crawl.LoadEverythingAsync();

        Assert.Single((await ReportAsync()).Entries, entry => entry.Kind == ImportReportKind.MilestoneMadeTask);
    }

    [Fact]
    public async Task A_project_loaded_again_after_its_load_broke_off_is_reported_once()
    {
        await CrawlAsBacklogsAsync("Spring release");
        await StartAsync(ImportLoadKind.Trial, "Spring release");
        await _crawl.UntilLoadedAsync();
        ImportLoad load;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            await db.ImportLoads.ExecuteUpdateAsync(set => set.SetProperty(row => row.State, ImportLoadState.Running), Ct);
            await db.ImportLoadProjects.ExecuteUpdateAsync(set => set.SetProperty(project => project.IsDone, false), Ct);
            load = await db.ImportLoads.SingleAsync(Ct);
        }

        await using (AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<IJobHandler<ImportSlice>>().HandleAsync(new ImportSlice(load.Id, load.Slice), Ct);

        await using HasanaDbContext check = _workspace.Server.OpenDatabase();
        Assert.True(await check.ImportLoadProjects.AllAsync(project => project.IsDone, Ct));
        Assert.Equal([ImportReportKind.TargetFinishDropped], await check.ImportReportEntries.Select(entry => entry.Kind).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_report_comes_a_page_at_a_time()
    {
        string updates = string.Join(',', Enumerable.Range(1, ImportReportQuery.PAGE_SIZE).Select(number => $$"""{"gid":"{{7000 + number}}","title":"Week {{number}}"}"""));
        _crawl.Asana.Changed["status_updates/1001"] = $$"""{"data":[{{updates}}]}""";
        await CrawlAsBacklogsAsync("Spring release");
        await StartAsync(ImportLoadKind.Trial, "Spring release");
        await _crawl.UntilLoadedAsync();

        ImportReportView first = await ReportAsync();
        ImportReportView second = await _crawl.Load.GetReportAsync(new ImportReportQuery { Pages = 2 }, Ct);

        Assert.Equal((ImportReportQuery.PAGE_SIZE, ImportReportQuery.PAGE_SIZE + 1), (first.Entries.Count, first.Count));
        Assert.Equal(ImportReportQuery.PAGE_SIZE + 1, second.Entries.Count);
        Assert.Equal(first.Entries, second.Entries.Take(ImportReportQuery.PAGE_SIZE));
    }

    private async Task CrawlAsBacklogsAsync(params string[] names)
    {
        await _crawl.CrawlAsync();
        foreach (string name in names)
            await ChooseBacklogAsync(name);
    }

    private async Task ChooseBacklogAsync(string name) => await _workspace.Server.Api<IAsanaMappingService>(_workspace.Admin.Browser)
        .ChangeKindAsync(new ProjectKindChoice { ProjectId = await ProjectIdAsync(name), Kind = ProjectKind.Backlog }, Ct);

    private async Task IncludeOldSiteAsync(bool isIncluded) =>
        await _crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await ProjectIdAsync("Old site"), IsIncluded = isIncluded }, Ct);

    private async Task StartAsync(ImportLoadKind kind, string name) => await _crawl.Load.StartAsync(new ImportLoadForm { Kind = kind, ProjectIds = [await ProjectIdAsync(name)] }, Ct);

    private Task<ImportReportView> ReportAsync(long? load = null) => _crawl.Load.GetReportAsync(new ImportReportQuery { LoadId = load }, Ct);

    /// <summary>Moves the clock on until the load that runs has written to its report.</summary>
    private async Task UntilEntriesAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        for (int attempt = 0; attempt < 400; attempt++)
        {
            if (await db.ImportReportEntries.AnyAsync(Ct))
                return;

            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The load wrote nothing to its report.");
    }

    private async Task AssertNoEntriesAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.False(await db.ImportReportEntries.AnyAsync(Ct));
    }

    private async Task<long> ProjectIdAsync(string name) => (await _crawl.Import.GetAsync(Ct)).Projects.Single(project => project.Name == name).Id;
}
