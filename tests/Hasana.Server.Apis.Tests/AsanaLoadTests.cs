using Hasana.Application.Import;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The load of the Raw crawl into Hasana: a trial that can be removed and the one bulk import.</summary>
public sealed class AsanaLoadTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    private IImportLoadService Load => _workspace.Server.Api<IImportLoadService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, _ => { });
        _crawl = new AsanaCrawlDriver(_workspace);
        long team = await _workspace.CreateTeamAsync("Art");
        _lead = await _workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        _crawl.Staff([("600", "Lina Haddad", "lina@example.com"), ("601", "Nour Aziz", "nour@example.com")]);
    }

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
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaNotReady, () => Load.StartAsync(Trial(1), Ct));
        await _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.CrawlNotFinished, () => Load.StartAsync(Trial(1), Ct));
    }

    [Fact]
    public async Task A_trial_brings_in_the_tasks_with_their_Asana_times_and_one_import_entry()
    {
        await _crawl.CrawlAsync();
        long project = await ProjectIdAsync("Spring release");

        await Load.StartAsync(Trial(project), Ct);
        AsanaImportView view = await UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Finished, view.Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<TaskItem> tasks = await db.Tasks.Where(task => task.ImportLoadId != null).ToListAsync(Ct);
        Assert.Equal(["2001", "2002", "2003"], tasks.Select(task => task.AsanaGid).Order());
        TaskItem hero = tasks.Single(task => task.AsanaGid == "2001");
        Assert.Equal(new DateTimeOffset(2025, 3, 1, 10, 0, 0, TimeSpan.Zero), hero.ClosedAt);
        Assert.Equal(WorkStatus.Done, hero.Status);
        Assert.Null(hero.RequesterId);
        Assert.Equal(1, await db.TaskActivities.CountAsync(activity => activity.TaskId == hero.Id, Ct));
        Assert.Equal(ActivityKind.ImportedFromAsana, (await db.TaskActivities.SingleAsync(activity => activity.TaskId == hero.Id, Ct)).Kind);
        Assert.Equal(1, await db.TaskLikes.CountAsync(Ct));
        Assert.Equal("Looks good", (await db.Comments.SingleAsync(Ct)).Body);
    }

    [Fact]
    public async Task Asana_files_are_copied_and_the_others_become_links()
    {
        await _crawl.CrawlAsync();
        await Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<Attachment> attachments = await db.Attachments.ToListAsync(Ct);
        Assert.Single(attachments, attachment => attachment.Url == "https://docs.google.com/document/d/brief");
        Assert.Single(attachments, attachment => attachment.StorageKey != null);
    }

    [Fact]
    public async Task People_are_created_without_notices_and_the_admins_get_one_notice()
    {
        await _crawl.CrawlAsync();
        await Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(1, await db.People.CountAsync(person => person.Email == "lina@example.com", Ct));
        IReadOnlyList<InboxItemView> notices = await _workspace.Server.Api<IInboxService>(_workspace.Admin.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Single(notices, item => item.Kind == NoticeKind.ImportFinished);
        Assert.DoesNotContain(notices, item => item.Kind is NoticeKind.Assigned or NoticeKind.MentionedYou);
    }

    [Fact]
    public async Task Removing_the_trial_removes_what_it_added_and_leaves_the_people()
    {
        await _crawl.CrawlAsync();
        await Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await UntilLoadedAsync();
        int people;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            people = await db.People.CountAsync(Ct);

        await Load.RemoveTrialAsync(Ct);

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            Assert.Equal(0, await db.Tasks.CountAsync(task => task.ImportLoadId != null, Ct));
            Assert.Equal(0, await db.Comments.CountAsync(Ct));
            Assert.Equal(0, await db.Attachments.CountAsync(Ct));
            Assert.Equal(people, await db.People.CountAsync(Ct));
        }

        Assert.Null((await _crawl.Import.GetAsync(Ct)).Load);
        await TestWorkspace.AssertRefusedAsync(Refusal.NoTrial, () => Load.RemoveTrialAsync(Ct));
    }

    [Fact]
    public async Task Only_one_trial_stands_and_a_bulk_import_waits_for_it_to_go()
    {
        await _crawl.CrawlAsync();
        await Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await UntilLoadedAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.TrialLoaded, async () => await Load.StartAsync(Trial(await ProjectIdAsync("Old site")), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TrialLoaded, () => Load.StartAsync(Bulk(), Ct));

        await Load.RemoveTrialAsync(Ct);
        await Load.StartAsync(Bulk(), Ct);
        Assert.Equal(ImportLoadState.Finished, (await UntilLoadedAsync()).Load!.State);
    }

    [Fact]
    public async Task A_bulk_import_refuses_a_workspace_with_tasks_but_not_one_with_only_deleted_tasks()
    {
        await _crawl.CrawlAsync();
        long project = await _lead.CreateProjectAsync("Native", await TeamIdAsync());
        long task = await _lead.QuickAddAsync(project, "Existing");

        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceHasTasks, () => Load.StartAsync(Bulk(), Ct));

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(set => set.SetProperty(item => item.DeletedAt, _workspace.Server.Clock.GetUtcNow()), Ct);

        await Load.StartAsync(Bulk(), Ct);
        Assert.Equal(ImportLoadState.Finished, (await UntilLoadedAsync()).Load!.State);
    }

    [Fact]
    public async Task A_project_with_no_team_refuses_the_load()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1004", "Loose", null));
        await _crawl.CrawlAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.ImportProjectsHaveNoTeam, () => Load.StartAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportProjectsHaveNoTeam, async () => await Load.StartAsync(Trial(await ProjectIdAsync("Loose")), Ct));
        await Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
    }

    [Fact]
    public async Task A_trial_needs_projects_that_were_crawled()
    {
        await _crawl.CrawlAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.NoImportProjects, () => Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaProject, () => Load.StartAsync(Trial(999_999), Ct));
    }

    [Fact]
    public async Task A_failed_load_removes_everything_it_added_and_tells_the_admins()
    {
        await _crawl.CrawlAsync();
        _workspace.Server.Files.IsFailing = true;
        await Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);

        AsanaImportView view = await UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Failed, view.Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(0, await db.Tasks.CountAsync(task => task.ImportLoadId != null, Ct));
        IReadOnlyList<InboxItemView> notices = await _workspace.Server.Api<IInboxService>(_workspace.Admin.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Single(notices, item => item.Kind == NoticeKind.ImportFailed);
    }

    [Fact]
    public async Task Stopping_a_running_load_removes_what_it_added()
    {
        await _crawl.CrawlAsync();
        _workspace.Server.Files.IsSilent = true;
        await Load.StartAsync(Bulk(), Ct);

        await Load.StopAsync(Ct);

        Assert.Equal(ImportLoadState.Stopped, (await _crawl.Import.GetAsync(Ct)).Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(0, await db.Tasks.CountAsync(task => task.ImportLoadId != null, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoTrial, () => Load.RemoveTrialAsync(Ct));
    }

    private static ImportLoadForm Trial(long project) => new() { Kind = ImportLoadKind.Trial, ProjectIds = [project] };

    private static ImportLoadForm Bulk() => new() { Kind = ImportLoadKind.Bulk };

    private async Task<long> ProjectIdAsync(string name) => (await _crawl.Import.GetAsync(Ct)).Projects.Single(project => project.Name == name).Id;

    private async Task<long> TeamIdAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == "Art").Select(team => team.Id).SingleAsync(Ct);
    }

    private async Task<AsanaImportView> UntilLoadedAsync()
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            AsanaImportView view = await _crawl.Import.GetAsync(Ct);
            if (view.Load is { State: not ImportLoadState.Running })
                return view;

            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The load did not end.");
        return null!;
    }
}
