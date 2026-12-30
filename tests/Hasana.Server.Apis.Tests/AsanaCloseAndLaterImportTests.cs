using Hasana.Application.Import;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What follows the bulk import: a project crawled later is imported on its own, and the admin closes the import.</summary>
public sealed class AsanaCloseAndLaterImportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string SHARED_TASKS = """
        {"data":[{"gid":"2001","name":"Build the hero","num_subtasks":0},{"gid":"2004","name":"Only in the old site","num_subtasks":0}]}
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    public async ValueTask InitializeAsync()
    {
        (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);
        _crawl.Asana.Changed["projects/1002/tasks"] = SHARED_TASKS;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_project_is_imported_later_only_after_the_bulk_import()
    {
        await _crawl.CrawlAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.BulkNotImported, async () => await _crawl.Load.StartAsync(Later(await _crawl.ProjectIdAsync("Old site")), Ct));
    }

    [Fact]
    public async Task A_project_skipped_at_the_crawl_is_imported_later_as_another_home_for_the_tasks_already_in_Hasana()
    {
        await CrawlSkippingAsync("Old site");
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await _crawl.UntilLoadedAsync();
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            Assert.Equal(["Spring release"], await db.Projects.Where(project => project.ImportLoadId != null).Select(project => project.Name).ToListAsync(Ct));

        await IncludeAsync("Old site");
        await _crawl.CrawlAgainAsync();
        long old = await _crawl.ProjectIdAsync("Old site");
        Assert.False((await _crawl.Import.GetAsync(Ct)).Projects.Single(project => project.Id == old).IsImported);
        await _crawl.Load.StartAsync(Later(old), Ct);
        AsanaImportView view = await _crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadKind.Project, view.Load!.Kind);
        Assert.Equal(ImportLoadState.Finished, view.Load.State);
        Assert.True(view.Projects.Single(project => project.Id == old).IsImported);
        await using HasanaDbContext check = _workspace.Server.OpenDatabase();
        Assert.Equal(1, await check.Tasks.CountAsync(task => task.AsanaGid == "2001", Ct));
        TaskItem shared = await check.Tasks.SingleAsync(task => task.AsanaGid == "2001", Ct);
        Assert.Equal(2, await check.TaskHomes.CountAsync(home => home.TaskId == shared.Id, Ct));
        Assert.Equal(1, await check.Tasks.CountAsync(task => task.AsanaGid == "2004", Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectImported, () => _crawl.Load.StartAsync(Later(old), Ct));
    }

    [Fact]
    public async Task A_later_import_loads_one_project_that_was_crawled()
    {
        await CrawlSkippingAsync("Old site");
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await _crawl.UntilLoadedAsync();
        await IncludeAsync("Old site");

        await TestWorkspace.AssertRefusedAsync(Refusal.NoImportProjects, () => _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Project }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoImportProjects, async () => await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Project, ProjectIds = [await _crawl.ProjectIdAsync("Old site"), await _crawl.ProjectIdAsync("Spring release")] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaProject, async () => await _crawl.Load.StartAsync(Later(await _crawl.ProjectIdAsync("Old site")), Ct));
    }

    [Fact]
    public async Task A_later_import_that_fails_removes_what_it_added_and_leaves_the_rest()
    {
        await CrawlSkippingAsync("Spring release");
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await _crawl.UntilLoadedAsync();
        await IncludeAsync("Spring release");
        await _crawl.CrawlAgainAsync();
        long spring = await _crawl.ProjectIdAsync("Spring release");
        _workspace.Server.Files.IsFailing = true;

        await _crawl.Load.StartAsync(Later(spring), Ct);
        AsanaImportView failed = await _crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Failed, failed.Load!.State);
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            Assert.Equal(["Old site"], await db.Projects.Where(project => project.ImportLoadId != null).Select(project => project.Name).ToListAsync(Ct));
            Assert.Equal(0, await db.Tasks.CountAsync(task => task.AsanaGid == "2002" || task.AsanaGid == "2003", Ct));
            Assert.Equal(1, await db.Tasks.CountAsync(task => task.AsanaGid == "2001", Ct));
        }

        _workspace.Server.Files.IsFailing = false;
        await _crawl.Load.StartAsync(Later(spring), Ct);
        Assert.Equal(ImportLoadState.Finished, (await _crawl.UntilLoadedAsync()).Load!.State);
    }

    [Fact]
    public async Task A_later_import_that_succeeded_stays_and_a_trial_does_not_remove_it()
    {
        await CrawlSkippingAsync("Old site");
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await _crawl.UntilLoadedAsync();
        await IncludeAsync("Old site");
        await _crawl.CrawlAgainAsync();
        await _crawl.Load.StartAsync(Later(await _crawl.ProjectIdAsync("Old site")), Ct);
        await _crawl.UntilLoadedAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.NoTrial, () => _crawl.Load.RemoveTrialAsync(Ct));

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.Projects.CountAsync(project => project.ImportLoadId != null, Ct));
    }

    [Fact]
    public async Task Closing_the_import_deletes_the_token_and_leaves_the_page_read_only_but_for_the_Raw_crawl()
    {
        await _crawl.CrawlAsync();
        long project = await _crawl.ProjectIdAsync("Spring release");
        long art = await TeamIdAsync();

        AsanaImportView closed = await _crawl.Import.CloseImportAsync(Ct);

        Assert.True(closed.IsClosed);
        Assert.Null(closed.Token);
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            AsanaImport import = await db.AsanaImports.SingleAsync(Ct);
            Assert.Equal(string.Empty, import.Token);
            Assert.NotNull(import.ClosedAt);
        }

        Func<Task>[] calls =
        [
            () => _crawl.Import.CloseImportAsync(Ct),
            () => _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct),
            () => _crawl.Import.GetWorkspacesAsync(Ct),
            () => _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct),
            () => _crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = project, IsIncluded = false }, Ct),
            () => _crawl.Import.StartCrawlAsync(Ct),
            () => _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct),
            () => _crawl.Load.StartAsync(Later(project), Ct),
            () => _crawl.Load.RemoveTrialAsync(Ct),
            () => _workspace.Server.Api<IAsanaMappingService>(_workspace.Admin.Browser).ChangeTeamAsync(new ProjectTeamChoice { ProjectId = project, TeamId = art }, Ct),
            () => _workspace.Server.Api<IAsanaMappingService>(_workspace.Admin.Browser).ChangeKindAsync(new ProjectKindChoice { ProjectId = project, Kind = ProjectKind.Delivery }, Ct),
            () => _workspace.Server.Api<IAsanaMappingService>(_lead.Browser).SignOffAsync(new ProjectSignOff { ProjectId = project }, Ct),
            () => _workspace.Server.Api<IAsanaMappingService>(_lead.Browser).SendBackAsync(new ProjectSendBack { ProjectId = project, Note = "Wrong team" }, Ct),
        ];
        foreach (Func<Task> call in calls)
            await TestWorkspace.AssertRefusedAsync(Refusal.ImportClosed, call);

        AsanaImportView afterDeleting = await _crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion { ProjectId = project }, Ct);
        Assert.True(afterDeleting.IsClosed);
    }

    [Fact]
    public async Task Closing_the_import_reaches_the_mapping_a_lead_has_open_and_the_deleted_crawl_has_no_end()
    {
        await _crawl.CrawlAsync();
        Assert.NotNull((await _crawl.Import.GetAsync(Ct)).Crawl.EndedAt);
        ChangeSignal onLead = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(LiveItem.ImportMapping, onLead.SignalAsync);
        await onLead.DrainAsync();

        await _crawl.Import.CloseImportAsync(Ct);

        await onLead.WaitAsync();
        Assert.True((await _workspace.Server.Api<IAsanaMappingService>(_lead.Browser).GetAsync(new AsanaMappingQuery(), Ct)).IsClosed);
        CrawlView deleted = (await _crawl.Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct)).Crawl;
        Assert.Equal((CrawlState.NotStarted, null), (deleted.State, deleted.EndedAt));
    }

    [Fact]
    public async Task Closing_the_import_takes_the_notices_of_the_mapping_away()
    {
        await _crawl.CrawlAsync();
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            Assert.True(await db.InboxItems.AnyAsync(item => item.Kind == NoticeKind.MappingAwaitsSignOff, Ct));

        await _crawl.Import.CloseImportAsync(Ct);

        await using HasanaDbContext after = _workspace.Server.OpenDatabase();
        Assert.False(await after.InboxItems.AnyAsync(item => item.Kind == NoticeKind.MappingAwaitsSignOff || item.Kind == NoticeKind.MappingSentBack, Ct));
    }

    [Fact]
    public async Task Closing_the_import_refreshes_the_Inboxes_it_takes_notices_from()
    {
        await _crawl.CrawlAsync();
        long recipient;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            recipient = await db.InboxItems.Where(item => item.Kind == NoticeKind.MappingAwaitsSignOff).Select(item => item.RecipientId).FirstAsync(Ct);

        Assert.Equal(_lead.Id, recipient);
        ChangeSignal onInbox = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _lead.Id), onInbox.SignalAsync);
        await onInbox.DrainAsync();

        await _crawl.Import.CloseImportAsync(Ct);

        await onInbox.WaitAsync();
    }

    [Fact]
    public async Task The_import_closes_also_before_any_bulk_import_and_only_while_nothing_runs_and_no_trial_remains()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [await _crawl.ProjectIdAsync("Spring release")] }, Ct);
        await _crawl.UntilLoadedAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.TrialLoaded, () => _crawl.Import.CloseImportAsync(Ct));
        await _crawl.Load.RemoveTrialAsync(Ct);

        _workspace.Server.Files.IsSilent = true;
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportRunning, () => _crawl.Import.CloseImportAsync(Ct));
        await _crawl.Load.StopAsync(Ct);

        Assert.True((await _crawl.Import.CloseImportAsync(Ct)).IsClosed);
    }

    [Fact]
    public async Task The_view_says_what_keeps_the_import_from_closing()
    {
        await _crawl.CrawlAsync();
        Assert.Null((await _crawl.Import.GetAsync(Ct)).CloseRefusal);
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [await _crawl.ProjectIdAsync("Spring release")] }, Ct);
        await _crawl.UntilLoadedAsync();
        Assert.Equal(Refusal.TrialLoaded, (await _crawl.Import.GetAsync(Ct)).CloseRefusal);
        await _crawl.Load.RemoveTrialAsync(Ct);

        _workspace.Server.Files.IsSilent = true;
        await _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        Assert.Equal(Refusal.ImportRunning, (await _crawl.Import.GetAsync(Ct)).CloseRefusal);
        await _crawl.Load.StopAsync(Ct);

        Assert.True((await _crawl.Import.CloseImportAsync(Ct)).IsClosed);
        Assert.Null((await _crawl.Import.GetAsync(Ct)).CloseRefusal);
    }

    [Fact]
    public async Task Closing_the_import_while_a_load_starts_lets_only_one_of_them_win()
    {
        await _crawl.CrawlAsync();
        _workspace.Server.Files.IsSilent = true;

        Task<Refusal?> start = RefusalOfAsync(() => _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct));
        Task<Refusal?> close = RefusalOfAsync(() => _crawl.Import.CloseImportAsync(Ct));
        Refusal?[] refused = await Task.WhenAll(start, close);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        bool isClosed = await db.AsanaImports.AnyAsync(import => import.ClosedAt != null, Ct);
        bool isLoading = await db.ImportLoads.AnyAsync(Ct);
        Assert.NotEqual(isClosed, isLoading);
        Assert.Equal(isClosed ? Refusal.ImportClosed : Refusal.ImportRunning, refused.Single(refusal => refusal is not null));
    }

    [Fact]
    public async Task Only_a_workspace_admin_closes_the_import()
    {
        await _crawl.CrawlAsync();
        IAsanaImportService lead = _workspace.Server.Api<IAsanaImportService>(_lead.Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => lead.CloseImportAsync(Ct));
    }

    private static async Task<Refusal?> RefusalOfAsync(Func<Task> call)
    {
        try
        {
            await call();
            return null;
        }
        catch (RefusedException exception)
        {
            return exception.Reason;
        }
    }

    private static ImportLoadForm Later(long project) => new() { Kind = ImportLoadKind.Project, ProjectIds = [project] };

    private async Task CrawlSkippingAsync(string name)
    {
        await _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await _crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await _crawl.ProjectIdAsync(name), IsIncluded = false }, Ct);
        await _crawl.CrawlAgainAsync();
    }

    private async Task IncludeAsync(string name) =>
        await _crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await _crawl.ProjectIdAsync(name), IsIncluded = true }, Ct);

    private async Task<long> TeamIdAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == "Art").Select(team => team.Id).SingleAsync(Ct);
    }
}
