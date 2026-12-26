using System.Net;
using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Domain.Activity;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The dependencies between Asana tasks, as a load makes them or drops them into its Import report.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaDependencyImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    [Fact]
    public async Task Dependencies_of_every_type_arrive_within_and_across_projects_moving_no_dates_and_telling_and_recording_nothing()
    {
        Hold("1001", new Shown("2101") { Due = "2027-01-20" }, new Shown("2102"), new Shown("2103"));
        Hold("1002", new Shown("2104"), new Shown("2105") { Due = "2027-01-10" });
        Link(("2101", "2105"), "finish_to_start");
        Link(("2105", "2102"), "start_to_start");
        Link(("2102", "2103"), "finish_to_finish");
        Link(("2104", "2103"), "start_to_finish");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal(
            [
                ("2101", "2105", DependencyType.FinishToStart), ("2102", "2103", DependencyType.FinishToFinish), ("2104", "2103", DependencyType.StartToFinish),
                ("2105", "2102", DependencyType.StartToStart),
            ], await LinksAsync());
        await AssertNothingKeptAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(new DateOnly(2027, 1, 10), await db.Tasks.Where(task => task.AsanaGid == "2105").Select(task => task.DueDate).SingleAsync(Ct));
        Assert.All(await db.TaskActivities.Select(activity => activity.Kind).ToListAsync(Ct), kind => Assert.Equal(ActivityKind.ImportedFromAsana, kind));
        Assert.False(await db.InboxItems.AnyAsync(item => item.TaskId != null, Ct));
        Assert.Empty((await Crawl.ReportAsync()).Entries);
    }

    [Fact]
    public async Task A_dependency_whose_type_Asana_does_not_give_is_finish_to_start()
    {
        Hold("1001", new Shown("2101"), new Shown("2102"), new Shown("2103"));
        Link(("2101", "2102"), "start_to_start");
        Link(("2102", "2103"), "some_new_type");
        Crawl.Asana.Errors["tasks/2102/dependencies"] = HttpStatusCode.Forbidden;
        Crawl.Asana.Errors["tasks/2101/dependents"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal([("2101", "2102", DependencyType.FinishToStart), ("2102", "2103", DependencyType.FinishToStart)], await LinksAsync());
    }

    [Theory]
    [InlineData("1001", "2101")]
    [InlineData("1001", "2103")]
    [InlineData("1002", "2101")]
    [InlineData("1002", "2103")]
    public async Task The_types_and_names_Asana_gives_at_one_end_of_a_dependency_are_kept_when_it_refuses_them_at_the_other(string project, string refused)
    {
        if (project == "1001")
            Hold("1001", new Shown("2101"), new Shown("2103"));
        else
        {
            Hold("1001", new Shown("2101"));
            Hold("1002", new Shown("2103"));
        }

        Link(("2101", "2103"), "start_to_start");
        Link(("2103", "2101"), "finish_to_finish");
        Crawl.Asana.Errors[$"tasks/{refused}/dependencies"] = HttpStatusCode.Forbidden;
        Crawl.Asana.Errors[$"tasks/{refused}/dependents"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        (string blocking, string blocked, DependencyType type) = Assert.Single(await LinksAsync());
        Assert.Equal(blocking == "2101" ? DependencyType.StartToStart : DependencyType.FinishToFinish, type);
        ImportReportRow circle = Assert.Single((await Crawl.ReportAsync()).Entries);
        Assert.Equal((ImportReportKind.DependencyCircleDropped, $"Task {blocking}", $"Task {blocked}"), (circle.Kind, circle.Subject, circle.WaitsOn));
    }

    [Theory]
    [InlineData(SPRING, OLD)]
    [InlineData(OLD, SPRING)]
    public async Task A_dependency_of_a_task_that_came_in_as_a_subtask_too_belongs_to_the_listed_Milestone_whichever_loads_first(string backlog, string delivery)
    {
        const string alpha = """{"gid":"2101","name":"Alpha","resource_subtype":"milestone","num_subtasks":0,"dependencies":[{"gid":"2102"}]}""";
        Crawl.Fill(GidOf(backlog), """[{"gid":"2100","name":"Launch","num_subtasks":1}]""");
        Crawl.Asana.Changed["tasks/2100/subtasks"] = $$"""{"data":[{{alpha}}]}""";
        Crawl.Fill(GidOf(delivery), $$"""[{{alpha}},{"gid":"2102","name":"Beta","num_subtasks":0}]""");
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(backlog, ProjectKind.Backlog);
        await Crawl.ChooseKindAsync(delivery, ProjectKind.Delivery);

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.Tasks.CountAsync(task => task.AsanaGid == "2101", Ct));
        TaskItem blocked = await db.Dependencies.Select(link => link.BlockedTask).SingleAsync(Ct);
        Assert.Equal(("2101", true, null), (blocked.AsanaGid, blocked.IsMilestone, blocked.ParentId));
    }

    [Fact]
    public async Task Dependencies_whose_other_task_was_not_imported_are_dropped_listed_and_not_restored_by_a_later_import()
    {
        Hold("1001", new Shown("2101"), new Shown("2102"));
        Hold("1002", new Shown("2103"), new Shown("2104"));
        Link(("2103", "2101"), "finish_to_start");
        Link(("2102", "2104"), "finish_to_start");
        Name(new Reference("1001", "2102", "dependencies", "2999"));
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await Crawl.CrawlAgainAsync();

        await Crawl.LoadEverythingAsync();

        ImportReportView bulk = await Crawl.ReportAsync();
        Assert.All(bulk.Entries, entry => Assert.Equal((ImportReportKind.DependencyEndMissing, "Spring release"), (entry.Kind, entry.SourceName)));
        Assert.Equal([("Task 2101", "Task 2103"), ("Task 2102", "2999"), ("Task 2104", "Task 2102")], bulk.Entries.Select(entry => (entry.Subject!, entry.WaitsOn!)).Order());

        await IncludeOldSiteAsync(isIncluded: true);
        await Crawl.CrawlAgainAsync();
        await Crawl.StartAsync(ImportLoadKind.Project, OLD);
        await Crawl.UntilLoadedAsync();

        Assert.Empty(await LinksAsync());
        await AssertNothingKeptAsync();
        ImportReportView later = await Crawl.ReportAsync();
        Assert.Equal([("Task 2101", "Task 2103"), ("Task 2104", "Task 2102")], later.Entries.Select(entry => (entry.Subject!, entry.WaitsOn!)).Order());
    }

    [Fact]
    public async Task A_trial_drops_the_dependencies_on_projects_it_did_not_take_and_leaves_nothing_once_removed()
    {
        Hold("1001", new Shown("2101"), new Shown("2102"));
        Hold("1002", new Shown("2103"));
        Link(("2101", "2102"), "finish_to_start");
        Link(("2103", "2101"), "finish_to_start");
        await Crawl.CrawlAsync();

        await Crawl.StartAsync(ImportLoadKind.Trial, "Spring release");
        await Crawl.UntilLoadedAsync();

        Assert.Equal([("2101", "2102", DependencyType.FinishToStart)], await LinksAsync());
        Assert.Equal([("Task 2101", "Task 2103")], (await Crawl.ReportAsync()).Entries.Select(entry => (entry.Subject!, entry.WaitsOn!)));

        await Crawl.Load.RemoveTrialAsync(Ct);
        Assert.Empty(await LinksAsync());
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task An_approval_that_becomes_a_deliverable_keeps_no_dependency_and_the_loss_is_listed()
    {
        Crawl.Staff([("600", "Lina Haddad", Lead.Email)]);
        Crawl.Fill("1001", """[{"gid":"2101","name":"Task 2101","num_subtasks":1},{"gid":"2102","name":"Task 2102","num_subtasks":0,"dependencies":[{"gid":"2190"}]}]""");
        Crawl.Asana.Changed["tasks/2101/subtasks"] = """
            {"data":[{"gid":"2190","name":"Approve it","resource_subtype":"approval","approval_status":"pending","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"},"dependents":[{"gid":"2102"}]}]}
            """;
        Crawl.Asana.Changed["tasks/2102/dependencies"] = """{"data":[{"gid":"2190","name":"Approve it","dependency_type":"finish_to_start"}]}""";
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Empty(await LinksAsync());
        ImportReportRow entry = Assert.Single((await Crawl.ReportAsync()).Entries);
        Assert.Equal((ImportReportKind.DependencyEndMissing, "Approve it"), (entry.Kind, entry.WaitsOn));
    }

    [Fact]
    public async Task Dependencies_that_close_a_circle_or_pass_the_most_a_task_may_have_are_dropped_and_listed()
    {
        string[] many = Enumerable.Range(2200, Dependency.MAX_PER_TASK + 1).Select(number => number.ToString()).ToArray();
        Hold("1001", [new Shown("2101"), new Shown("2102"), new Shown("2103"), .. many.Select(gid => new Shown(gid))]);
        Link(("2101", "2102"), "finish_to_start");
        Link(("2102", "2101"), "finish_to_start");
        foreach (string gid in many)
            Link((gid, "2103"), "finish_to_start");

        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        List<(string Blocking, string Blocked, DependencyType Type)> links = await LinksAsync();
        Assert.Equal(Dependency.MAX_PER_TASK, links.Count(link => link.Blocked == "2103"));
        Assert.Single(links, link => link.Blocked != "2103");
        Assert.Equal([ImportReportKind.DependencyCircleDropped, ImportReportKind.DependencyPastLimitDropped], (await Crawl.ReportAsync()).Entries.Select(entry => entry.Kind).Order());
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task A_project_loaded_again_and_a_step_killed_between_two_pages_double_and_lose_no_dependency_and_no_report_entry()
    {
        const int linkCount = 107;
        string[] gids = Enumerable.Range(2300, 15).Select(number => number.ToString()).ToArray();
        Hold("1001", [.. gids.Select(gid => new Shown(gid)), new Shown("2400"), new Shown("2401")]);
        Hold("1002", new Shown("2900"));
        foreach ((string blocking, string blocked) in gids.SelectMany((gid, index) => gids.Skip(index + 1).Select(later => (gid, later))))
            Link((blocking, blocked), "finish_to_start");

        Link(("2400", "2401"), "finish_to_start");
        Link(("2401", "2900"), "start_to_start");
        Name(new Reference("1001", gids[0], "dependencies", "2998"));
        Name(new Reference("1001", "2401", "dependents", "2999"));
        long load = await Crawl.LoadProjectsAsync();
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
        {
            await db.ImportLoadProjects.Where(project => project.Project.Gid == "1001").ExecuteUpdateAsync(set => set.SetProperty(project => project.IsDone, false), Ct);
            Assert.Equal(linkCount + 2, await db.ImportedDependencies.CountAsync(Ct));
        }

        await Crawl.RunSliceAsync(load);
        await KillOnceBlockedAsync(load, "2400");

        int made = (await LinksAsync()).Count;
        Assert.InRange(made, 1, linkCount - 1);
        await Crawl.RunSliceAsync(load);
        await Crawl.RunSliceAsync(load);

        List<(string Blocking, string Blocked, DependencyType Type)> links = await LinksAsync();
        Assert.Equal(linkCount, links.Count);
        Assert.Contains(("2401", "2900", DependencyType.StartToStart), links);
        Assert.Equal([ImportReportKind.DependencyEndMissing, ImportReportKind.DependencyEndMissing], (await Crawl.ReportAsync()).Entries.Select(entry => entry.Kind));
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task A_dependency_on_a_task_deleted_while_the_load_runs_is_listed_and_one_linked_by_hand_meanwhile_keeps_its_type()
    {
        Hold("1001", new Shown("2101"), new Shown("2102"), new Shown("2103"));
        Link(("2101", "2102"), "finish_to_start");
        Link(("2102", "2103"), "finish_to_start");
        long load = await Crawl.LoadProjectsAsync();
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
        {
            Dictionary<string, long> ids = await db.Tasks.ToDictionaryAsync(task => task.AsanaGid!, task => task.Id, Ct);
            await db.Database.ExecuteSqlAsync($"INSERT INTO dependencies (blocking_task_id, blocked_task_id, type) VALUES ({ids["2101"]}, {ids["2102"]}, {(int)DependencyType.StartToStart})", Ct);
            await db.Database.ExecuteSqlAsync($"UPDATE tasks SET deleted_at = now() WHERE id = {ids["2103"]}", Ct);
        }

        await Crawl.RunSliceAsync(load);
        await Crawl.RunSliceAsync(load);

        await using HasanaDbContext after = Workspace.Server.OpenDatabase();
        Assert.Equal(DependencyType.StartToStart, (await after.Dependencies.SingleAsync(Ct)).Type);
        Assert.Equal(ImportLoadState.Finished, (await after.ImportLoads.SingleAsync(Ct)).State);
        ImportReportRow dropped = Assert.Single((await Crawl.ReportAsync()).Entries);
        Assert.Equal((ImportReportKind.DependencyEndDeleted, "Task 2103", "Task 2102"), (dropped.Kind, dropped.Subject, dropped.WaitsOn));
    }

    [Fact]
    public async Task A_load_whose_projects_cannot_be_joined_is_tried_again_and_then_fails_and_removes_what_it_added()
    {
        long load = await LoadLinkedInPortfolioAsync();

        await WhileLinkingFailsAsync(async () =>
        {
            for (int tried = 1; tried < IImportProgress.STEP_TRIES; tried++)
                await Assert.ThrowsAnyAsync<Exception>(() => Crawl.RunSliceAsync(load));

            await using HasanaDbContext db = Workspace.Server.OpenDatabase();
            Assert.Equal(ImportLoadState.Running, (await db.ImportLoads.SingleAsync(Ct)).State);
            Assert.Equal(2, await db.Tasks.CountAsync(Ct));
            await Crawl.RunSliceAsync(load);
        });

        await AssertRemovedAsync(ImportLoadState.Failed);
    }

    [Fact]
    public async Task A_fault_that_passes_while_the_projects_are_joined_costs_the_load_nothing()
    {
        long load = await LoadLinkedInPortfolioAsync();
        await WhileLinkingFailsAsync(() => Assert.ThrowsAnyAsync<Exception>(() => Crawl.RunSliceAsync(load)));

        for (int step = 0; step < 3; step++)
            await Crawl.RunSliceAsync(load);

        Assert.Equal([("2101", "2102", DependencyType.FinishToStart)], await LinksAsync());
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(ImportLoadState.Finished, (await db.ImportLoads.SingleAsync(Ct)).State);
        Assert.Equal(1, await db.PortfolioItems.CountAsync(Ct));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_load_stopped_before_or_after_its_projects_are_joined_leaves_nothing(int steps)
    {
        long load = await LoadLinkedInPortfolioAsync();
        for (int step = 0; step < steps; step++)
            await Crawl.RunSliceAsync(load);

        await Crawl.Load.StopAsync(Ct);

        await AssertRemovedAsync(ImportLoadState.Stopped);
    }

    /// <summary>Brings in the projects of a load whose Spring release, in a portfolio, holds two tasks of which one waits on the other, leaving the step that joins them.</summary>
    private async Task<long> LoadLinkedInPortfolioAsync()
    {
        Crawl.OfferPortfolios(("4001", "Launches", ["1001"]));
        Hold("1001", new Shown("2101"), new Shown("2102"));
        Link(("2101", "2102"), "finish_to_start");
        return await Crawl.LoadProjectsAsync();
    }

    /// <summary>Runs <paramref name="act" /> while no dependency can be added.</summary>
    private async Task WhileLinkingFailsAsync(Func<Task> act)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE dependencies ADD CONSTRAINT test_refuse_linking CHECK (false)", Ct);
        try
        {
            await act();
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE dependencies DROP CONSTRAINT test_refuse_linking", CancellationToken.None);
        }
    }

    /// <summary>Asserts that the load ended in <paramref name="state" /> with nothing it added left.</summary>
    private async Task AssertRemovedAsync(ImportLoadState state)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        ImportLoad ended = await db.ImportLoads.SingleAsync(Ct);
        Assert.Equal((state, false), (ended.State, ended.IsKept));
        Assert.False(await db.Tasks.IgnoreQueryFilters().AnyAsync(Ct));
        Assert.False(await db.Projects.IgnoreQueryFilters().AnyAsync(project => project.AsanaGid != null, Ct));
        Assert.False(await db.Portfolios.AnyAsync(Ct));
        Assert.False(await db.ImportReportEntries.AnyAsync(Ct));
        Assert.Empty(await LinksAsync());
        await AssertNothingKeptAsync();
    }

    /// <summary>Has Asana list <paramref name="tasks" /> in the project <paramref name="project" />, each named "Task" and its id.</summary>
    private void Hold(string project, params Shown[] tasks) => Crawl.Fill(project, new JsonArray(tasks.Select(task => (JsonNode)new JsonObject
    {
        ["gid"] = task.Gid,
        ["name"] = $"Task {task.Gid}",
        ["due_on"] = task.Due,
        ["num_subtasks"] = 0,
        ["dependencies"] = new JsonArray(),
        ["dependents"] = new JsonArray(),
    }).ToArray()).ToJsonString());

    /// <summary>Has Asana show, at both tasks, that the blocked one of <paramref name="tasks" /> waits on the blocking one, naming the type only in the lists of each task.</summary>
    private void Link((string Blocking, string Blocked) tasks, string type)
    {
        (string blocking, string blocked) = tasks;
        foreach (string project in new[] { "1001", "1002" })
        {
            Name(new Reference(project, blocked, "dependencies", blocking));
            Name(new Reference(project, blocking, "dependents", blocked));
        }

        Describe($"tasks/{blocked}/dependencies", new JsonObject { ["gid"] = blocking, ["resource_type"] = "task", ["name"] = $"Task {blocking}", ["dependency_type"] = type });
        Describe($"tasks/{blocking}/dependents", new JsonObject { ["gid"] = blocked, ["resource_type"] = "task", ["name"] = $"Task {blocked}", ["dependency_type"] = type });
    }

    private void Describe(string list, JsonObject task)
    {
        JsonObject reply = JsonNode.Parse(Crawl.Asana.Changed.GetValueOrDefault(list, """{"data":[]}"""))!.AsObject();
        reply["data"]!.AsArray().Add(task);
        Crawl.Asana.Changed[list] = reply.ToJsonString();
    }

    /// <summary>Has the record of a task name another by its id alone, where its project lists it.</summary>
    private void Name(Reference reference)
    {
        string list = $"projects/{reference.Project}/tasks";
        JsonObject reply = JsonNode.Parse(Crawl.Asana.Changed[list])!.AsObject();
        foreach (JsonObject task in reply["data"]!.AsArray().OfType<JsonObject>().Where(task => task["gid"]!.GetValue<string>() == reference.Gid))
            task[reference.Field]!.AsArray().Add(new JsonObject { ["gid"] = reference.Other, ["resource_type"] = "task" });

        Crawl.Asana.Changed[list] = reply.ToJsonString();
    }

    private async Task IncludeOldSiteAsync(bool isIncluded) =>
        await Crawl.Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = await Crawl.ProjectIdAsync(OLD), IsIncluded = isIncluded }, Ct);

    /// <summary>Every dependency, by the Asana ids of its blocking and its blocked task.</summary>
    private async Task<List<(string Blocking, string Blocked, DependencyType Type)>> LinksAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return (await db.Dependencies.Select(link => new { Blocking = link.BlockingTask.AsanaGid!, Blocked = link.BlockedTask.AsanaGid!, link.Type }).ToListAsync(Ct))
            .Select(link => (link.Blocking, link.Blocked, link.Type)).Order().ToList();
    }

    private async Task AssertNothingKeptAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.False(await db.ImportedDependencies.AnyAsync(Ct));
    }

    /// <summary>The task <paramref name="Other" /> among the <paramref name="Field" /> of the task <paramref name="Gid" /> of a project.</summary>
    private readonly record struct Reference(string Project, string Gid, string Field, string Other);

    /// <summary>A task Asana shows, due on <see cref="Due" />.</summary>
    private sealed record Shown(string Gid)
    {
        public string? Due { get; init; }
    }
}
