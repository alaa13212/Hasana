using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Start dates and Milestones of imported tasks, and which project owns a Milestone that a Backlog and a Delivery project list.</summary>
public sealed class AsanaTaskPlanImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    /// <summary>A milestone given to Lina that Asana counts two subtasks of, beside an ordinary task.</summary>
    private const string SHARED = """
        [{"gid":"2100","name":"Launch","resource_subtype":"milestone","due_on":"2027-02-01","num_subtasks":2,"assignee":{"gid":"600","name":"Lina Haddad"}},
        {"gid":"2200","name":"Write copy","due_on":"2027-02-02","num_subtasks":0}]
        """;

    private const string AUTUMN = "Autumn release";

    private static readonly DateOnly TODAY = DateOnly.FromDateTime(HasanaServer.START.UtcDateTime);

    [Theory]
    [InlineData(ProjectKind.Delivery)]
    [InlineData(ProjectKind.Backlog)]
    public async Task Tasks_and_subtasks_arrive_with_their_start_dates_whichever_the_kind_of_their_project(ProjectKind kind)
    {
        Crawl.Fill("1001", """
            [{"gid":"2100","name":"Write copy","start_on":"2027-01-04","due_on":"2027-01-08","num_subtasks":1},
            {"gid":"2101","name":"Film","start_at":"2027-01-11T09:00:00.000Z","due_at":"2027-01-12T15:00:00.000Z","num_subtasks":0},
            {"gid":"2102","name":"Print","due_on":"2027-01-08","num_subtasks":0}]
            """);
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """{"data":[{"gid":"2103","name":"Proofread","start_on":"2027-01-08","due_on":"2027-01-08","num_subtasks":0}]}""";
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(SPRING, kind);

        await Crawl.LoadEverythingAsync();

        Dictionary<string, TaskItem> tasks = await TasksAsync();
        Assert.Equal((new DateOnly(2027, 1, 4), new DateOnly(2027, 1, 8), new DateOnly(2027, 1, 8)), (tasks["2100"].StartDate, tasks["2100"].DueDate, tasks["2100"].OriginalDueDate));
        Assert.Equal((new DateOnly(2027, 1, 11), new DateOnly(2027, 1, 12)), (tasks["2101"].StartDate, tasks["2101"].DueDate));
        Assert.Null(tasks["2102"].StartDate);
        Assert.Equal(new DateOnly(2027, 1, 8), tasks["2103"].StartDate);
        Assert.Empty(await Crawl.LossesAsync());
    }

    [Fact]
    public async Task A_start_date_that_no_task_of_Hasana_may_have_is_listed()
    {
        Crawl.Fill("1001", """[{"gid":"2100","name":"Write copy","start_on":"2027-01-04","num_subtasks":0}]""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Null((await TasksAsync())["2100"].StartDate);
        ImportReportRow entry = Assert.Single(await Crawl.LossesAsync());
        Assert.Equal((ImportReportKind.TaskStartDateDropped, "Write copy", new DateOnly(2027, 1, 4)), (entry.Kind, entry.Subject, entry.Date));
        Assert.NotNull(entry.Task?.Path);
    }

    [Fact]
    public async Task Milestones_of_a_Delivery_project_stay_milestones_with_their_assignment_dated_or_not()
    {
        Crawl.Fill("1001", """
            [{"gid":"2100","name":"Launch","resource_subtype":"milestone","due_on":"2027-02-01","num_subtasks":1,"assignee":{"gid":"600","name":"Lina Haddad"}},
            {"gid":"2101","name":"Some day","resource_subtype":"milestone","num_subtasks":0},
            {"gid":"2102","name":"Kick-off","resource_subtype":"milestone","due_on":"2026-01-05","completed":true,"completed_at":"2026-01-04T10:00:00.000Z","num_subtasks":0}]
            """);
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """{"data":[{"gid":"2103","name":"Sign-off","resource_subtype":"milestone","due_on":"2027-01-20","num_subtasks":0}]}""";
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Dictionary<string, TaskItem> tasks = await TasksAsync();
        Assert.All(tasks.Values, task => Assert.Equal((true, null), (task.IsMilestone, task.OriginalDueDate)));
        Assert.Equal((Lead.Id, await TeamIdAsync(SPRING), new DateOnly(2027, 2, 1)), (tasks["2100"].AssigneeId, tasks["2100"].AssigneeTeamId, tasks["2100"].DueDate));
        Assert.Equal((null, null, null), (tasks["2101"].DueDate, tasks["2101"].AssigneeId, tasks["2101"].IntakeEnteredAt));
        Assert.True(tasks["2102"].IsReachedMilestone);
        Assert.Equal(new DateOnly(2027, 1, 20), tasks["2103"].DueDate);
        Assert.Empty(await Crawl.LossesAsync());
    }

    [Theory]
    [InlineData(SPRING, OLD)]
    [InlineData(OLD, SPRING)]
    public async Task A_milestone_with_a_pending_approval_arrives_In_review_with_no_pause(string backlog, string delivery)
    {
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """
            {"data":[{"gid":"2300","name":"Approve","resource_subtype":"approval","approval_status":"pending","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"}}]}
            """;
        await ShareAsync((backlog, delivery), """[{"gid":"2100","name":"Launch","resource_subtype":"milestone","due_on":"2027-02-01","num_subtasks":1}]""");

        await Crawl.LoadEverythingAsync();

        TaskItem milestone = Assert.Single((await TasksAsync()).Values);
        Assert.Equal((true, WorkStatus.InReview), (milestone.IsMilestone, milestone.Status));
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.False(await db.DueDatePauses.AnyAsync(Ct));
    }

    [Theory]
    [InlineData(SPRING, OLD)]
    [InlineData(OLD, SPRING)]
    public async Task Nobody_is_told_of_a_milestone_whose_date_passed_before_the_import_only_of_one_that_passes_after_it(string backlog, string delivery)
    {
        await ShareAsync((backlog, delivery), $$"""
            [{"gid":"2100","name":"Passed","resource_subtype":"milestone","due_on":"{{TODAY.AddDays(-1):yyyy-MM-dd}}","num_subtasks":0},
            {"gid":"2101","name":"Coming","resource_subtype":"milestone","due_on":"{{TODAY:yyyy-MM-dd}}","num_subtasks":0}]
            """);

        await Crawl.LoadEverythingAsync();
        await Workspace.Server.RunCheckAsync<LateMilestoneWorker>();
        Assert.Equal(0, await Workspace.ToldAsync(Lead, NoticeKind.MilestoneLate));

        Workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await Workspace.Server.RunCheckAsync<LateMilestoneWorker>();
        Assert.Equal(1, await Workspace.ToldAsync(Lead, NoticeKind.MilestoneLate));
    }

    [Theory]
    [InlineData(SPRING, OLD)]
    [InlineData(OLD, SPRING)]
    public async Task A_milestone_in_a_Backlog_and_a_Delivery_project_belongs_to_the_Delivery_project_whichever_loads_first_and_is_not_listed(string backlog, string delivery)
    {
        long games = await Workspace.CreateTeamAsync("Games");
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """
            {"data":[{"gid":"2101","name":"Book the hall","due_on":"2027-01-20","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"}},
            {"gid":"2102","name":"Hall booked","resource_subtype":"milestone","num_subtasks":0}]}
            """;
        await ShareAsync((backlog, delivery), SHARED);
        await SetTeamAsync(delivery, games);

        await Crawl.LoadEverythingAsync();

        long owner = await ProjectIdAsync(delivery);
        Dictionary<string, TaskItem> tasks = await TasksAsync();
        Assert.All(["2100", "2101", "2102"], gid => Assert.Equal(owner, tasks[gid].ProjectId));
        Assert.Equal([("2100", true), ("2101", false), ("2102", true), ("2200", false)], tasks.OrderBy(task => task.Key, StringComparer.Ordinal).Select(task => (task.Key, task.Value.IsMilestone)));
        Assert.All(["2100", "2101"], gid => Assert.Equal((Lead.Id, games), (tasks[gid].AssigneeId, tasks[gid].AssigneeTeamId)));
        Assert.Equal((new DateOnly(2027, 2, 1), null), (tasks["2100"].DueDate, tasks["2100"].OriginalDueDate));
        Assert.Equal(new DateOnly(2027, 1, 20), tasks["2101"].OriginalDueDate);
        Assert.Equal(await ProjectIdAsync(OLD), tasks["2200"].ProjectId);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(4, await db.TaskHomes.CountAsync(Ct));
        Assert.DoesNotContain(await Crawl.LossesAsync(), entry => entry.Kind == ImportReportKind.MilestoneMadeTask);
    }

    [Theory]
    [InlineData(SPRING, OLD)]
    [InlineData(OLD, SPRING)]
    public async Task A_milestone_that_is_a_subtask_in_a_Backlog_and_listed_in_a_Delivery_project_is_not_lost_and_not_listed(string backlog, string delivery)
    {
        Crawl.Fill(GidOf(backlog), """[{"gid":"2100","name":"Launch","num_subtasks":2}]""");
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """
            {"data":[{"gid":"2101","name":"Alpha","resource_subtype":"milestone","num_subtasks":0},{"gid":"2102","name":"Beta","resource_subtype":"milestone","num_subtasks":0}]}
            """;
        Crawl.Fill(GidOf(delivery), """[{"gid":"2101","name":"Alpha","resource_subtype":"milestone","num_subtasks":0}]""");
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(backlog, ProjectKind.Backlog);
        await Crawl.ChooseKindAsync(delivery, ProjectKind.Delivery);

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.True(await db.Tasks.AnyAsync(task => task.AsanaGid == "2101" && task.IsMilestone && task.ParentId == null, Ct));
        Assert.Equal(["Beta"], (await Crawl.LossesAsync()).Where(entry => entry.Kind == ImportReportKind.MilestoneMadeTask).Select(entry => entry.Subject));
    }

    [Fact]
    public async Task A_later_import_of_a_Delivery_project_leaves_a_milestone_that_arrived_as_an_ordinary_task_one()
    {
        Crawl.Fill("1001", SHARED);
        Crawl.Fill("1002", SHARED);
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await Crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await Crawl.ProjectIdAsync(OLD), IsIncluded = false }, Ct);
        await Crawl.CrawlAgainAsync();
        await Crawl.ChooseKindAsync(SPRING, ProjectKind.Backlog);
        await Crawl.LoadEverythingAsync();
        await Crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await Crawl.ProjectIdAsync(OLD), IsIncluded = true }, Ct);
        await Crawl.CrawlAgainAsync();
        await Crawl.ChooseKindAsync(OLD, ProjectKind.Delivery);

        await Crawl.StartAsync(ImportLoadKind.Project, OLD);
        await Crawl.UntilLoadedAsync();

        TaskItem launch = (await TasksAsync())["2100"];
        Assert.Equal((false, await ProjectIdAsync(SPRING), new DateOnly(2027, 2, 1)), (launch.IsMilestone, launch.ProjectId, launch.OriginalDueDate));
        Assert.Empty(await Crawl.LossesAsync());
    }

    [Theory]
    [InlineData(SPRING, OLD)]
    [InlineData(OLD, SPRING)]
    public async Task The_start_date_a_milestone_loses_is_listed_under_its_Delivery_project_whichever_loads_first(string backlog, string delivery)
    {
        await ShareAsync((backlog, delivery), """[{"gid":"2100","name":"Launch","resource_subtype":"milestone","start_on":"2027-01-25","due_on":"2027-02-01","num_subtasks":0}]""");

        await Crawl.LoadEverythingAsync();

        TaskItem launch = Assert.Single((await TasksAsync()).Values);
        Assert.Equal((true, null, new DateOnly(2027, 2, 1)), (launch.IsMilestone, launch.StartDate, launch.DueDate));
        ImportReportRow entry = Assert.Single(await Crawl.LossesAsync());
        Assert.Equal((ImportReportKind.TaskStartDateDropped, delivery, "Launch", new DateOnly(2027, 1, 25)), (entry.Kind, entry.SourceName, entry.Subject, entry.Date));
        Assert.NotNull(entry.Task?.Path);
    }

    [Theory]
    [InlineData("1001", "1002")]
    [InlineData("1002", "1001")]
    public async Task The_start_date_a_milestone_loses_is_listed_once_when_it_is_a_subtask_in_a_Backlog(string backlog, string delivery)
    {
        const string launch = """[{"gid":"2101","name":"Launch","resource_subtype":"milestone","start_on":"2027-01-25","due_on":"2027-02-01","num_subtasks":0}]""";
        Crawl.Fill(backlog, """[{"gid":"2100","name":"Plan","num_subtasks":1}]""");
        Crawl.Asana.Changed["tasks/2100/subtasks"] = $$"""{"data":{{launch}}}""";
        Crawl.Fill(delivery, launch);
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(backlog == "1001" ? SPRING : OLD, ProjectKind.Backlog);
        await Crawl.ChooseKindAsync(delivery == "1001" ? SPRING : OLD, ProjectKind.Delivery);

        await Crawl.LoadEverythingAsync();

        Assert.Single(await Crawl.LossesAsync(), entry => entry.Kind == ImportReportKind.TaskStartDateDropped);
    }

    [Theory]
    [InlineData(AUTUMN, OLD)]
    [InlineData(OLD, AUTUMN)]
    [InlineData(SPRING, AUTUMN)]
    public async Task A_milestone_in_a_Backlog_and_two_Delivery_projects_belongs_to_the_Delivery_project_that_loads_first(string backlog, string owner)
    {
        Crawl.Offer(("1001", SPRING, "Art"), ("1002", OLD, "Art"), ("1003", AUTUMN, "Art"));
        const string launch = """[{"gid":"2100","name":"Launch","resource_subtype":"milestone","due_on":"2027-02-01","num_subtasks":0}]""";
        Crawl.Fill("1003", launch);
        await ShareAsync((SPRING, OLD), launch);
        foreach (string project in new[] { SPRING, OLD, AUTUMN })
            await Crawl.ChooseKindAsync(project, project == backlog ? ProjectKind.Backlog : ProjectKind.Delivery);

        await Crawl.LoadEverythingAsync();

        TaskItem milestone = Assert.Single((await TasksAsync()).Values);
        Assert.Equal((true, await ProjectIdAsync(owner)), (milestone.IsMilestone, milestone.ProjectId));
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(3, await db.TaskHomes.CountAsync(home => home.TaskId == milestone.Id, Ct));
        Assert.Empty(await Crawl.LossesAsync());
    }

    [Fact]
    public async Task Milestones_handed_over_by_a_step_killed_half_way_and_run_again_all_belong_to_the_Delivery_project()
    {
        const int count = 101;
        string[] gids = Enumerable.Range(2100, count).Select(number => number.ToString()).ToArray();
        await ShareAsync((OLD, SPRING), $"[{string.Join(',', gids.Select(gid => $$"""{"gid":"{{gid}}","name":"Launch {{gid}}","resource_subtype":"milestone","due_on":"2027-02-01","num_subtasks":0}"""))}]");
        long load = await Crawl.LoadCrawledProjectsAsync();
        long delivery = await ProjectIdAsync(SPRING);

        await KillOnceBlockedAsync(load, gids[^1]);

        Assert.InRange((await TasksAsync()).Values.Count(task => task.ProjectId == delivery), 1, count - 1);
        await Crawl.RunSliceAsync(load);
        await Crawl.RunSliceAsync(load);

        Dictionary<string, TaskItem> tasks = await TasksAsync();
        Assert.Equal(count, tasks.Count);
        Assert.All(tasks.Values, task => Assert.Equal((true, delivery), (task.IsMilestone, task.ProjectId)));
        Assert.Empty(await Crawl.LossesAsync());
    }

    [Fact]
    public async Task A_milestone_taken_off_the_Delivery_project_while_its_hand_over_waits_stays_a_task_of_the_Backlog_and_listed()
    {
        await ShareAsync((OLD, SPRING), """
            [{"gid":"2100","name":"Launch","resource_subtype":"milestone","num_subtasks":0},{"gid":"2101","name":"Sign-off","resource_subtype":"milestone","num_subtasks":0}]
            """);
        long load = await Crawl.LoadCrawledProjectsAsync();
        long delivery = await ProjectIdAsync(SPRING);
        await using (HasanaDbContext rival = Workspace.Server.OpenDatabase())
        {
            await using IDbContextTransaction change = await rival.Database.BeginTransactionAsync(Ct);
            await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE asana_gid = '2100' FOR UPDATE", Ct);
            Task joining = Crawl.RunSliceAsync(load);
            await Workspace.WaitForBlockedAsync(1);
            await rival.Database.ExecuteSqlAsync($"DELETE FROM task_homes WHERE project_id = {delivery} AND task_id = (SELECT id FROM tasks WHERE asana_gid = '2100')", Ct);
            await change.CommitAsync(Ct);
            await joining;
        }

        await Crawl.RunSliceAsync(load);

        Dictionary<string, TaskItem> tasks = await TasksAsync();
        Assert.Equal((false, await ProjectIdAsync(OLD)), (tasks["2100"].IsMilestone, tasks["2100"].ProjectId));
        Assert.Equal((true, delivery), (tasks["2101"].IsMilestone, tasks["2101"].ProjectId));
        Assert.Equal(["Launch"], (await Crawl.LossesAsync()).Select(entry => entry.Subject));
    }

    /// <summary>Crawls the two <paramref name="projects" />, each to arrive as its kind, both listing <paramref name="tasks" />.</summary>
    private async Task ShareAsync((string Backlog, string Delivery) projects, string tasks)
    {
        Crawl.Fill("1001", tasks);
        Crawl.Fill("1002", tasks);
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(projects.Backlog, ProjectKind.Backlog);
        await Crawl.ChooseKindAsync(projects.Delivery, ProjectKind.Delivery);
    }

    private async Task SetTeamAsync(string project, long team) =>
        await Workspace.Server.Api<IAsanaMappingService>(Workspace.Admin.Browser).ChangeTeamAsync(new ProjectTeamChoice { ProjectId = await Crawl.ProjectIdAsync(project), TeamId = team }, Ct);

    private async Task<Dictionary<string, TaskItem>> TasksAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Tasks.AsNoTracking().ToDictionaryAsync(task => task.AsanaGid!, Ct);
    }

    private async Task<long> ProjectIdAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Projects.Where(project => project.Name == name).Select(project => project.Id).SingleAsync(Ct);
    }

    private async Task<long> TeamIdAsync(string project)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Projects.Where(row => row.Name == project).Select(row => row.TeamId).SingleAsync(Ct);
    }
}
