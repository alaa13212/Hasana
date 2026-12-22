using Hasana.Application.Import;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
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
        const string shared = """{"data":[{"gid":"2100","name":"Alpha","resource_subtype":"milestone","num_subtasks":0}]}""";
        _crawl.Asana.Changed["projects/1001/tasks"] = shared;
        _crawl.Asana.Changed["projects/1002/tasks"] = shared;
        await CrawlAsBacklogsAsync("Spring release", "Old site");

        await _crawl.LoadEverythingAsync();

        Assert.Single((await ReportAsync()).Entries, entry => entry.Kind == ImportReportKind.MilestoneMadeTask);
    }

    [Fact]
    public async Task A_milestone_that_is_a_subtask_and_is_listed_in_a_project_too_is_reported_once()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2100","name":"Launch","num_subtasks":2},{"gid":"2101","name":"Alpha","resource_subtype":"milestone","num_subtasks":0}]}
            """;
        _crawl.Asana.Changed["tasks/2100/subtasks"] = """
            {"data":[{"gid":"2101","name":"Alpha","resource_subtype":"milestone","num_subtasks":0},{"gid":"2102","name":"Beta","resource_subtype":"milestone","num_subtasks":0}]}
            """;
        _crawl.Asana.Changed["projects/1002/tasks"] = """{"data":[{"gid":"2102","name":"Beta","resource_subtype":"milestone","num_subtasks":0}]}""";
        await CrawlAsBacklogsAsync("Spring release", "Old site");

        await _crawl.LoadEverythingAsync();

        Assert.Equal(["Alpha", "Beta"], (await ReportAsync()).Entries.Where(entry => entry.Kind == ImportReportKind.MilestoneMadeTask).Select(entry => entry.Subject).Order());
    }

    [Fact]
    public async Task A_project_loaded_again_after_its_load_broke_off_is_reported_once()
    {
        await CrawlAsBacklogsAsync("Spring release");
        ImportSlice slice = await BreakOffTrialAsync("Spring release");

        await RunAsync(slice);

        await using HasanaDbContext check = _workspace.Server.OpenDatabase();
        Assert.True(await check.ImportLoadProjects.AllAsync(project => project.IsDone, Ct));
        Assert.Equal([ImportReportKind.TargetFinishDropped], await check.ImportReportEntries.Select(entry => entry.Kind).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_kind_and_team_changed_as_the_project_arrives_are_those_it_arrives_with()
    {
        long games = await _workspace.CreateTeamAsync("Games");
        await _crawl.CrawlAsync();
        ImportSlice slice = await BreakOffTrialAsync("Spring release");
        long asanaProject = await ProjectIdAsync("Spring release");
        await using HasanaDbContext rival = _workspace.Server.OpenDatabase();
        Task loading = Task.CompletedTask;

        await rival.ChangeHoldingImportAsync(async () =>
        {
            await rival.ProjectMappings.Where(row => row.ProjectId == asanaProject)
                .ExecuteUpdateAsync(set => set.SetProperty(row => row.Kind, ProjectKind.Backlog).SetProperty(row => row.TeamId, games), Ct);
            loading = RunAsync(slice);
            await _workspace.WaitForBlockedAsync(1);
        });
        await loading;

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Project arrived = await db.Projects.SingleAsync(Ct);
        Assert.Equal((ProjectKind.Backlog, games), (arrived.Kind, arrived.TeamId));
        Assert.Equal([ImportReportKind.TargetFinishDropped], await db.ImportReportEntries.Select(entry => entry.Kind).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_report_is_read_to_its_end_each_read_going_on_after_the_last_entry_of_the_one_before()
    {
        const int updateCount = (2 * ImportReportQuery.PAGE_SIZE) + 10;
        string updates = string.Join(',', Enumerable.Range(1, updateCount).Select(number =>
            $$"""{"gid":"{{7000 + number}}","title":"Week {{number}}"{{(number % 2 == 0 ? string.Empty : $",\"created_at\":\"2025-03-{(number % 28) + 1:00}T09:00:00.000Z\"")}}}"""));
        _crawl.Asana.Changed["status_updates/1001"] = $$"""{"data":[{{updates}}]}""";
        await CrawlAsBacklogsAsync("Spring release", "Old site");
        await _crawl.LoadEverythingAsync();

        List<ImportReportView> pages = [await ReportAsync()];
        while (pages[^1].Entries.Count > 0)
            pages.Add(await _crawl.Load.GetReportAsync(new ImportReportQuery { AfterId = pages[^1].Entries[^1].Id }, Ct));

        const int entryCount = updateCount + 2;
        Assert.Equal([50, 50, 12, 0], pages.Select(page => page.Entries.Count));
        Assert.All(pages, page => Assert.Equal(entryCount, page.Count));
        List<ImportReportRow> read = pages.SelectMany(page => page.Entries).ToList();
        Assert.Equal(entryCount, read.DistinctBy(entry => entry.Id).Count());
        Assert.Equal(["Old site", "Spring release"], read.Select(entry => entry.SourceName).Distinct());
        List<DateOnly?> days = read.Where(entry => entry.Kind == ImportReportKind.StatusUpdateDropped).Select(entry => entry.Date).ToList();
        Assert.Equal(days.OrderBy(day => day ?? DateOnly.MaxValue), days);
        Assert.Equal(pages[0].Entries, (await _crawl.Load.GetReportAsync(new ImportReportQuery { AfterId = TestWorkspace.UNKNOWN_ID }, Ct)).Entries);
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

    /// <summary>Loads the project <paramref name="name" /> as a trial, puts the trial back to running with the project still to load, and returns the slice that loads it.</summary>
    private async Task<ImportSlice> BreakOffTrialAsync(string name)
    {
        await StartAsync(ImportLoadKind.Trial, name);
        await _crawl.UntilLoadedAsync();
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        await db.ImportLoads.ExecuteUpdateAsync(set => set.SetProperty(load => load.State, ImportLoadState.Running), Ct);
        await db.ImportLoadProjects.ExecuteUpdateAsync(set => set.SetProperty(project => project.IsDone, false), Ct);
        return await db.ImportLoads.Select(load => new ImportSlice(load.Id, load.Slice)).SingleAsync(Ct);
    }

    private async Task RunAsync(ImportSlice slice)
    {
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IJobHandler<ImportSlice>>().HandleAsync(slice, Ct);
    }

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
