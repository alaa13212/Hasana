using System.Net;
using Hasana.Application.Import;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Import report lists of the files, lists and approvals of tasks that did not arrive as Asana held them.</summary>
public sealed class AsanaLostTaskImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private const string FILM = """[{"gid":"2100","name":"Film","num_subtasks":0}]""";

    private const string FILM_AND_CUT = """[{"gid":"2100","name":"Film","num_subtasks":1}]""";

    [Fact]
    public async Task Each_file_and_link_that_did_not_arrive_is_listed_with_its_name_and_a_link_to_its_task()
    {
        Crawl.Fill("1001", FILM);
        Crawl.Attach("2100", ("3100", "kept.png"), ("3101", "lost.png"), ("3102", "lost.png"));
        Crawl.Asana.Changed["attachments/2100"] = Crawl.Asana.Changed["attachments/2100"].Replace("]}", """,{"gid":"3103","name":"Brief","host":"external"}]}""");
        Crawl.Asana.Errors["attachments/3101"] = HttpStatusCode.Forbidden;
        Crawl.Asana.Errors["attachments/3102"] = HttpStatusCode.NotFound;

        await ImportAsync();

        IReadOnlyList<ImportReportRow> lost = await OfKindAsync(ImportReportKind.TaskFileDropped);
        Assert.Equal(["Brief", "lost.png", "lost.png"], lost.Select(entry => entry.Subject).Order());
        TaskItem film = await TaskAsync("2100");
        Assert.All(lost, entry => Assert.Equal(new ImportReportTask("Film", $"/projects/{film.ProjectId}?task={film.Id}"), entry.Task));
        Assert.All(lost, entry => Assert.Equal(SPRING, entry.SourceName));
    }

    [Fact]
    public async Task A_lost_file_of_an_approval_is_listed_with_the_task_its_review_is_on()
    {
        Crawl.Fill("1001", FILM_AND_CUT);
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """
            {"data":[{"gid":"2120","name":"Sign off","resource_subtype":"approval","approval_status":"approved","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"}}]}
            """;
        Crawl.Attach("2120", ("3101", "proof.pdf"));
        Crawl.Asana.Errors["attachments/3101"] = HttpStatusCode.Forbidden;
        Crawl.Asana.Errors["tasks/2120/stories"] = HttpStatusCode.Forbidden;

        await ImportAsync();

        Assert.Equal(("proof.pdf", "Film"), Told(Assert.Single(await OfKindAsync(ImportReportKind.TaskFileDropped))));
        Assert.Equal(("Sign off", "Film"), Told(Assert.Single(await OfKindAsync(ImportReportKind.CommentsUnavailable))));
        Assert.DoesNotContain(await Crawl.LossesAsync(), entry => entry.Kind == ImportReportKind.ApprovalApprovedMadeTask);
    }

    [Fact]
    public async Task What_a_subtask_lost_is_listed_once_though_a_second_project_lists_it_too()
    {
        Crawl.Fill("1001", FILM_AND_CUT);
        const string cut = """{"gid":"2101","name":"Cut","resource_subtype":"approval","approval_status":"pending","num_subtasks":0}""";
        Crawl.Asana.Changed["tasks/2100/subtasks"] = $$"""{"data":[{{cut}}]}""";
        Crawl.Fill("1002", $"[{cut}]");
        Crawl.Attach("2101", ("3101", "lost.png"));
        Crawl.Asana.Errors["attachments/3101"] = HttpStatusCode.Forbidden;
        Crawl.Asana.Errors["tasks/2101/stories"] = HttpStatusCode.Forbidden;

        await ImportAsync();

        Assert.Single(await OfKindAsync(ImportReportKind.TaskFileDropped));
        Assert.Single(await OfKindAsync(ImportReportKind.CommentsUnavailable));
        Assert.Single(await OfKindAsync(ImportReportKind.ApprovalPendingMadeTask));
    }

    [Fact]
    public async Task A_deleted_task_keeps_its_name_in_the_report_without_a_link()
    {
        Crawl.Fill("1001", FILM);
        Crawl.Attach("2100", ("3101", "lost.png"));
        Crawl.Asana.Errors["attachments/3101"] = HttpStatusCode.Forbidden;
        await ImportAsync();
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.Tasks.Where(task => task.AsanaGid == "2100").ExecuteUpdateAsync(set => set.SetProperty(task => task.DeletedAt, Workspace.Server.Clock.GetUtcNow()).SetProperty(task => task.DeletedById, Workspace.Admin.Id), Ct);

        Assert.Equal(new ImportReportTask("Film", null), Assert.Single(await OfKindAsync(ImportReportKind.TaskFileDropped)).Task);
    }

    [Fact]
    public async Task Lists_Asana_refused_from_the_first_crawl_on_are_marked_on_the_page_and_listed_as_left_out()
    {
        Crawl.Fill("1002", FILM_AND_CUT);
        foreach (string refused in (string[])["projects/1001/tasks", "projects/1001/sections", "status_updates/1001", "tasks/2100/subtasks", "tasks/2100/stories", "attachments/2100"])
            Crawl.Asana.Errors[refused] = HttpStatusCode.Forbidden;

        await ImportAsync();

        Assert.Equal([(OLD, false), (SPRING, true)], (await Crawl.Import.GetAsync(Ct)).Projects.Select(project => (project.Name, project.HasRefusedTasks)).Order());
        IReadOnlyList<ImportReportRow> losses = await Crawl.LossesAsync();
        Assert.Equal([ImportReportKind.TasksUnavailable, ImportReportKind.SectionsUnavailable, ImportReportKind.StatusUpdatesUnavailable], losses.Where(entry => entry.SourceName == SPRING).Select(entry => entry.Kind));
        ImportReportKind[] ofTask = [ImportReportKind.SubtasksUnavailable, ImportReportKind.CommentsUnavailable, ImportReportKind.AttachmentsUnavailable];
        Assert.Equal(ofTask, losses.Where(entry => entry.Task is not null).Select(entry => entry.Kind));
        Assert.All(losses.Where(entry => entry.Task is not null), entry => Assert.Equal(("Film", "Film"), Told(entry)));
    }

    [Fact]
    public async Task Lists_Asana_refused_to_a_later_crawl_come_from_the_earlier_one_with_all_on_them_and_are_listed_as_old()
    {
        Crawl.Fill("1001", FILM_AND_CUT);
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """{"data":[{"gid":"2101","name":"Cut","num_subtasks":0}]}""";
        Crawl.Asana.Changed["tasks/2101/stories"] = """{"data":[{"gid":"4001","type":"comment","text":"Shorter","created_by":{"gid":"600","name":"Lina Haddad"},"created_at":"2025-02-01T09:00:00.000Z"}]}""";
        Crawl.Attach("2101", ("3100", "cut.mov"));
        await Crawl.CrawlAsync();
        Crawl.Asana.Errors["projects/1001/tasks"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();
        Assert.True((await Crawl.Import.GetAsync(Ct)).Projects.Single(project => project.Name == SPRING).HasRefusedTasks);

        await Crawl.LoadEverythingAsync();

        Assert.Equal([ImportReportKind.TasksOutdated], (await Crawl.LossesAsync()).Select(entry => entry.Kind));
        TaskItem cut = await TaskAsync("2101");
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal("Shorter", await db.Comments.Where(comment => comment.TaskId == cut.Id).Select(comment => comment.Body).SingleAsync(Ct));
        Assert.Equal("cut.mov", await db.Attachments.Where(attachment => attachment.TaskId == cut.Id).Select(attachment => attachment.Name).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_refused_subtask_list_keeps_only_what_its_earlier_copy_leads_to()
    {
        Crawl.Fill("1001", """[{"gid":"2100","name":"Film","num_subtasks":1},{"gid":"2200","name":"Poster","num_subtasks":1}]""");
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """{"data":[{"gid":"2101","name":"Cut","num_subtasks":0}]}""";
        Crawl.Asana.Changed["tasks/2200/subtasks"] = """{"data":[{"gid":"2201","name":"Layout","num_subtasks":1}]}""";
        Crawl.Asana.Changed["tasks/2201/subtasks"] = """{"data":[{"gid":"2202","name":"Print","num_subtasks":0}]}""";
        Crawl.Attach("2202", ("3100", "print.pdf"));
        await Crawl.CrawlAsync();
        Crawl.Fill("1001", """[{"gid":"2100","name":"Film","num_subtasks":0},{"gid":"2200","name":"Poster","num_subtasks":1}]""");
        Crawl.Asana.Errors["tasks/2200/subtasks"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal(["Film", "Layout", "Poster", "Print"], (await db.Tasks.Where(task => task.AsanaGid != null).Select(task => task.Name).ToListAsync(Ct)).Order());
        Assert.Equal("print.pdf", await db.Attachments.Where(attachment => attachment.Task!.AsanaGid == "2202").Select(attachment => attachment.Name).SingleAsync(Ct));
        Assert.False(await db.RawItems.AnyAsync(item => item.Gid == "2101", Ct));
        ImportReportRow loss = Assert.Single(await Crawl.LossesAsync());
        Assert.Equal((ImportReportKind.SubtasksOutdated, "Poster"), (loss.Kind, loss.Subject));
    }

    [Fact]
    public async Task A_subtask_read_afresh_elsewhere_keeps_none_of_its_old_lists()
    {
        Crawl.Fill("1001", """[{"gid":"2100","name":"Film","num_subtasks":0},{"gid":"2200","name":"Poster","num_subtasks":1}]""");
        Crawl.Asana.Changed["tasks/2200/subtasks"] = """{"data":[{"gid":"2201","name":"Layout","num_subtasks":1}]}""";
        Crawl.Asana.Changed["tasks/2201/subtasks"] = """{"data":[{"gid":"2202","name":"Print","num_subtasks":0}]}""";
        await Crawl.CrawlAsync();
        Crawl.Fill("1001", """[{"gid":"2100","name":"Film","num_subtasks":1},{"gid":"2200","name":"Poster","num_subtasks":1}]""");
        Crawl.Asana.Changed["tasks/2100/subtasks"] = """{"data":[{"gid":"2201","name":"Layout","num_subtasks":0}]}""";
        Crawl.Asana.Errors["tasks/2200/subtasks"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.False(await db.Tasks.AnyAsync(task => task.AsanaGid == "2202", Ct));
    }

    [Fact]
    public async Task A_refused_attachment_list_keeps_the_files_of_its_earlier_copy()
    {
        Crawl.Fill("1001", FILM);
        Crawl.Attach("2100", ("3100", "cut.mov"));
        await Crawl.CrawlAsync();
        Crawl.Asana.Errors["attachments/2100"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal([ImportReportKind.AttachmentsOutdated], (await Crawl.LossesAsync()).Select(entry => entry.Kind));
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal("cut.mov", await db.Attachments.Where(attachment => attachment.Task!.AsanaGid == "2100").Select(attachment => attachment.Name).SingleAsync(Ct));
    }

    [Theory]
    [InlineData("tasks/2100/stories", ImportReportKind.CommentsOutdated)]
    [InlineData("projects/1001/sections", ImportReportKind.SectionsOutdated)]
    [InlineData("status_updates/1001", ImportReportKind.StatusUpdatesOutdated)]
    public async Task A_list_refused_to_a_later_crawl_arrives_as_the_earlier_one_read_it(string refused, ImportReportKind kind)
    {
        Crawl.Fill("1001", FILM);
        Crawl.Asana.Changed["tasks/2100/stories"] = """{"data":[{"gid":"4001","type":"comment","text":"Shorter","created_by":{"gid":"600","name":"Lina Haddad"},"created_at":"2025-02-01T09:00:00.000Z"}]}""";
        Crawl.Asana.Changed["projects/1001/sections"] = """{"data":[{"gid":"5001","name":"Shooting"}]}""";
        Crawl.Asana.Changed["status_updates/1001"] = """{"data":[{"gid":"6001","title":"Week 5","text":"On time","status_type":"on_track","author":{"gid":"600","name":"Lina Haddad"},"created_at":"2025-02-01T09:00:00.000Z"}]}""";
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(SPRING, ProjectKind.Delivery);
        Crawl.Asana.Errors[refused] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAgainAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal([ImportReportKind.StatusUpdateCommentsLeftOut, kind], (await Crawl.LossesAsync()).Select(entry => entry.Kind));
        TaskItem film = await TaskAsync("2100");
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.Equal("Shorter", await db.Comments.Where(comment => comment.TaskId == film.Id).Select(comment => comment.Body).SingleAsync(Ct));
        Assert.Equal("Shooting", await db.Sections.Where(section => section.ProjectId == film.ProjectId).Select(section => section.Name).SingleAsync(Ct));
        Assert.Equal(1, await db.StatusUpdates.CountAsync(update => update.ProjectId == film.ProjectId, Ct));
    }

    [Fact]
    public async Task A_task_list_Asana_shares_again_is_no_longer_marked()
    {
        Crawl.Asana.Errors["projects/1001/tasks"] = HttpStatusCode.Forbidden;
        await Crawl.CrawlAsync();
        Crawl.Asana.Errors.TryRemove("projects/1001/tasks", out _);
        await Crawl.CrawlAgainAsync();

        Assert.DoesNotContain((await Crawl.Import.GetAsync(Ct)).Projects, project => project.HasRefusedTasks);
        await Crawl.LoadEverythingAsync();
        Assert.Empty(await Crawl.LossesAsync());
    }

    [Theory]
    [InlineData("pending", ImportReportKind.ApprovalPendingMadeTask)]
    [InlineData("approved", ImportReportKind.ApprovalApprovedMadeTask)]
    [InlineData("rejected", ImportReportKind.ApprovalRejectedMadeTask)]
    [InlineData("changes_requested", ImportReportKind.ApprovalChangesRequestedMadeTask)]
    [InlineData("unheard_of", ImportReportKind.ApprovalMadeTask)]
    public async Task An_approval_on_its_own_and_one_without_an_approver_are_listed_with_their_status(string status, ImportReportKind kind)
    {
        Crawl.Fill("1001", $$"""
            [{"gid":"2100","name":"Launch","num_subtasks":1},
             {"gid":"2110","name":"Approve the launch","num_subtasks":0,"resource_subtype":"approval","approval_status":"{{status}}","assignee":{"gid":"600","name":"Lina Haddad"} }]
            """);
        Crawl.Asana.Changed["tasks/2100/subtasks"] = $$"""
            {"data":[{"gid":"2120","name":"Approve the copy","num_subtasks":0,"resource_subtype":"approval","approval_status":"{{status}}"}]}
            """;

        await ImportAsync();

        IReadOnlyList<ImportReportRow> losses = await Crawl.LossesAsync();
        Assert.All(losses, entry => Assert.Equal(kind, entry.Kind));
        Assert.Equal(["Approve the copy", "Approve the launch"], losses.Select(entry => entry.Subject).Order());
        Assert.All(losses, entry => Assert.NotNull(entry.Task!.Path));
    }

    private static (string? Subject, string? Task) Told(ImportReportRow entry) => (entry.Subject, entry.Task?.Name);

    private async Task ImportAsync()
    {
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(SPRING, ProjectKind.Delivery);
        await Crawl.LoadEverythingAsync();
    }

    private async Task<IReadOnlyList<ImportReportRow>> OfKindAsync(ImportReportKind kind) => (await Crawl.LossesAsync()).Where(entry => entry.Kind == kind).ToList();

    private async Task<TaskItem> TaskAsync(string gid)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.Tasks.SingleAsync(task => task.AsanaGid == gid, Ct);
    }
}
