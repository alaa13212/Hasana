using Hasana.Application.Import;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Recurring Asana tasks and the links between Asana tasks, as a load brings them in.</summary>
public sealed class AsanaLinkImportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;

    private IImportLoadService Load => _workspace.Server.Api<IImportLoadService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkersWithScanner);
        _crawl = new AsanaCrawlDriver(_workspace);
        long team = await _workspace.CreateTeamAsync("Art");
        await _workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        _crawl.Staff([("600", "Lina Haddad", "lina@example.com")]);
        _crawl.Asana.Changed["tasks/2001/subtasks"] = """{"data":[{"gid":"2003","name":"Crop the photos","completed":false,"num_subtasks":0}]}""";
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Links_to_Asana_tasks_become_Mentions_that_relate_the_tasks_across_projects()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":1,
            "notes":"Copy: https://app.asana.com/1/100/project/1001/task/2002?focus=true and the crop https://app.asana.com/0/0/2003/f"},
            {"gid":"2002","name":"Write copy","completed":false,"num_subtasks":0}]}
            """;
        _crawl.Asana.Changed["projects/1002/tasks"] = """{"data":[{"gid":"2004","name":"Archive the old site","completed":false,"num_subtasks":0}]}""";
        _crawl.Asana.Changed["tasks/2004/stories"] = """
            {"data":[{"gid":"4005","type":"comment","text":"Wait for https://app.asana.com/0/1001/2001 first","created_by":{"gid":"600","name":"Lina Haddad"}}]}
            """;
        await _crawl.CrawlAsync();

        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Dictionary<string, long> ids = await db.Tasks.ToDictionaryAsync(task => task.AsanaGid!, task => task.Id, Ct);
        TaskItem hero = await db.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct);
        Assert.Equal($"Copy: [](hasana:task/{ids["2002"]}) and the crop [](hasana:task/{ids["2003"]})", hero.Description);
        Comment comment = await db.Comments.Include(row => row.Mentions).SingleAsync(row => row.TaskId == ids["2004"], Ct);
        Assert.Equal($"Wait for [](hasana:task/{ids["2001"]}) first", comment.Body);
        Assert.Equal(ids["2001"], Assert.Single(comment.Mentions, mention => mention.Kind == MentionKind.Task).TargetId);
        List<(long, long)> links = (await db.RelatedTasks.Select(link => new { link.TaskId, link.RelatedId }).ToListAsync(Ct)).Select(link => (link.TaskId, link.RelatedId)).Order().ToList();
        Assert.Equal(new List<(long, long)> { (ids["2001"], ids["2002"]), (ids["2001"], ids["2004"]), (ids["2002"], ids["2001"]), (ids["2004"], ids["2001"]) }.Order(), links);
        Assert.DoesNotContain(await db.TaskActivities.Select(activity => activity.Kind).ToListAsync(Ct), kind => kind == ActivityKind.RelatedTaskAdded);
    }

    [Fact]
    public async Task A_link_to_an_Asana_task_the_load_did_not_bring_in_stays_as_it_was_written()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0,"notes":"See https://app.asana.com/0/1002/2004 and https://app.asana.com/0/1001/list"}]}
            """;
        await _crawl.CrawlAsync();
        long project = (await _crawl.Import.GetAsync(Ct)).Projects.Single(row => row.Name == "Spring release").Id;

        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [project] }, Ct);
        await UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal("See https://app.asana.com/0/1002/2004 and https://app.asana.com/0/1001/list", (await db.Tasks.SingleAsync(task => task.AsanaGid == "2001", Ct)).Description);
        Assert.Empty(await db.RelatedTasks.ToListAsync(Ct));
    }

    [Fact]
    public async Task A_recurring_Asana_task_arrives_as_a_one_off_task_and_nobody_is_told()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Weekly report","completed":false,"due_on":"2025-03-07","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"},
            "recurrence":{"type":"weekly","data":{"days_of_week":[5]}}}]}
            """;
        await _crawl.CrawlAsync();

        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        AsanaImportView view = await UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Finished, view.Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem report = await db.Tasks.SingleAsync(task => task.AsanaGid == "2001", Ct);
        Assert.Null(report.Repeat);
        Assert.Equal(new DateOnly(2025, 3, 7), report.DueDate);
        Assert.Empty(await db.InboxItems.Where(item => item.TaskId != null).ToListAsync(Ct));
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
