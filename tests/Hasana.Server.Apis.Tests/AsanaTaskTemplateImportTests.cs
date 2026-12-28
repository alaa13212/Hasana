using System.Net;
using Hasana.Application.Import;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Attachments;
using Hasana.Domain.Import;
using Hasana.Domain.Projects;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Task templates a load makes from the task templates of each crawled project, and what its report says of them.</summary>
public sealed class AsanaTaskTemplateImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    private const string BARE = """{"name":"Make a poster"}""";

    [Fact]
    public async Task A_template_brings_its_name_description_followers_fields_files_dates_other_projects_and_subtasks()
    {
        TestWorkspace.Member nour = await Workspace.AddPersonToAsync("Nour Aziz", (await TeamIdAsync("Art"), TeamRole.Member));
        Crawl.Staff([("600", "Lina Haddad", Lead.Email), ("601", "Nour Aziz", nour.Email)]);
        Crawl.Describe("1001", """{"custom_field_settings":[{"gid":"1","custom_field":{"gid":"71","name":"Size","type":"text"}}]}""");
        Crawl.Asana.Changed["workspaces/100/custom_fields"] = """{"data":[{"gid":"71","name":"Size","type":"text"}]}""";
        Crawl.Asana.Changed["attachments/3050"] = """{"data":{"gid":"3050","name":"Brand book","host":"external","resource_subtype":"external","view_url":"https://brand.example/book"}}""";
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", """
            {"name":"Make a poster","task_resource_subtype":"default_task","description":"Ask Lina",
            "relative_start_on":3,"relative_due_on":14,"followers":[{"gid":"600","name":"Lina Haddad"},{"gid":"601","name":"Nour Aziz"}],
            "custom_fields":[{"gid":"71","name":"Size","text_value":"A3","display_value":"A3"}],
            "attachments":[{"gid":"3001","name":"sketch.png","resource_subtype":"asana"},{"gid":"3050","name":"Brand book","resource_subtype":"external"}],
            "memberships":[{"project":{"gid":"1001","name":"Spring release"}},{"project":{"gid":"1002","name":"Old site"}}],
            "subtasks":[{"name":"Print it","task_resource_subtype":null,"description":"On matt paper","relative_due_on":0,"followers":[{"gid":"601","name":"Nour Aziz"}],
                "subtasks":[{"name":"Find a printer"}]},{"name":"Hang it"}]}
            """));

        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        TaskTemplate template = await TemplatesOf(db).Include(row => row.Project).Include(row => row.Tasks).ThenInclude(task => task.Projects).ThenInclude(listed => listed.Project).SingleAsync(Ct);
        Assert.Equal(("Poster", "8001", SPRING, true), (template.Name, template.AsanaGid, template.Project!.Name, template.ImportLoadId != null));
        List<TaskTemplateTask> tasks = template.Tasks.OrderBy(task => task.Position).ToList();
        Assert.Equal([("Make a poster", 0, "Ask Lina"), ("Print it", 1, "On matt paper"), ("Find a printer", 2, string.Empty), ("Hang it", 1, string.Empty)], tasks.Select(task => (task.Name, task.Depth, task.Description)));
        Assert.Equal([(2, 10), (null, 0), (null, null), (null, null)], tasks.Select(task => (task.StartAfter, task.DueAfter)));
        Assert.Equal(new[] { Lead.Id, nour.Id }.Order(), tasks[0].Followers.Select(follower => follower.PersonId).Order());
        Assert.Equal([nour.Id], tasks[1].Followers.Select(follower => follower.PersonId));
        Assert.Equal(["A3"], tasks[0].Fields.Select(field => field.Text));
        Assert.Equal([OLD], tasks[0].Projects.Select(listed => listed.Project.Name));
        Assert.All(tasks, task => Assert.Equal((TemplateAssigneeKind.Nobody, null), (task.AssigneeKind, task.AssigneeId)));
        List<Attachment> files = tasks[0].Attachments.OrderBy(attachment => attachment.Name).ToList();
        Assert.Equal([("Brand book", "https://brand.example/book", false), ("sketch.png", null, true)], files.Select(file => (file.Name, file.Url, file.StorageKey != null)));
        Assert.Equal([(ImportReportKind.TaskTemplateDetailsLeftOut, null, null), (ImportReportKind.TaskTemplateAssignsNobody, "Poster", null)], await TemplateLossesAsync());
    }

    [Fact]
    public async Task What_does_not_arrive_is_left_off_and_listed_under_its_template()
    {
        Crawl.Asana.Errors["attachments/3051"] = HttpStatusCode.NotFound;
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", """
            {"name":"Make a poster","task_resource_subtype":"approval","relative_start_on":9,"followers":[{"gid":"699","name":"Omar Said"}],
            "custom_fields":[{"gid":"79","name":"Budget","text_value":"9","display_value":"9"},{"gid":"78","name":"Empty","display_value":null}],
            "attachments":[{"gid":"3051","name":"Lost link","resource_subtype":"external"}],
            "memberships":[{"project":{"gid":"1099","name":"Lobby"}}],
            "subtasks":[{"name":"Print it","dependencies":[{"gid":"1"}]},{"name":"Later","task_resource_subtype":"section"}]}
            """));

        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();

        Assert.Equal(new (ImportReportKind, string?, string?)[]
        {
            (ImportReportKind.TaskTemplateDetailsLeftOut, null, null),
            (ImportReportKind.TaskTemplateAssignsNobody, "Poster", null),
            (ImportReportKind.TaskTemplateFollowerDropped, "Poster", "Omar Said"),
            (ImportReportKind.TaskTemplateProjectDropped, "Poster", "Lobby"),
            (ImportReportKind.TaskTemplateFileDropped, "Poster", "Lost link"),
            (ImportReportKind.TaskTemplateFieldDropped, "Poster", "Budget"),
            (ImportReportKind.TaskTemplateApprovalDropped, "Poster", null),
            (ImportReportKind.TaskTemplateStartDateDropped, "Poster", null),
            (ImportReportKind.TaskTemplateDependenciesDropped, "Poster", "Print it"),
            (ImportReportKind.TaskTemplateSubtaskDropped, "Poster", "Later"),
        }.Order(), (await TemplateLossesAsync()).Order());
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        TaskTemplate template = await TemplatesOf(db).SingleAsync(Ct);
        Assert.Equal(["Make a poster", "Print it"], template.Tasks.OrderBy(task => task.Position).Select(task => task.Name));
        Assert.All(template.Tasks, task => Assert.Equal((0, 0, 0, null), (task.Followers.Count, task.Fields.Count, task.Attachments.Count, task.StartAfter)));
    }

    [Fact]
    public async Task Days_past_the_most_a_template_keeps_are_shortened_and_listed()
    {
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", """{"name":"Make a poster","relative_start_on":1500,"relative_due_on":2000,"subtasks":[{"name":"Print it","relative_due_on":7}]}"""));
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal([(TaskTemplate.MAX_DAYS_AFTER_USE, TaskTemplate.MAX_DAYS_AFTER_USE), (null, 5)],
            (await TemplatesOf(db).SingleAsync(Ct)).Tasks.OrderBy(task => task.Position).Select(task => (task.StartAfter, task.DueAfter)));
        Assert.Equal([(ImportReportKind.TaskTemplateDetailsLeftOut, null, null), (ImportReportKind.TaskTemplateAssignsNobody, "Poster", null), (ImportReportKind.TaskTemplateDaysShortened, "Poster", null)],
            await TemplateLossesAsync());
    }

    [Fact]
    public async Task A_crawl_from_before_templates_were_read_is_named_once_and_no_project_is_said_to_be_refused()
    {
        OfferInBoth();
        await Crawl.CrawlAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await db.RawItems.Where(item => item.Kind == RawItemKind.TaskTemplates || item.Kind == RawItemKind.TaskTemplate || item.Kind == RawItemKind.ProjectTemplates).ExecuteDeleteAsync(Ct);

        await Crawl.LoadEverythingAsync();

        ImportReportRow said = Assert.Single(await Crawl.LossesAsync());
        Assert.Equal((ImportReportKind.TemplatesNotCrawled, true), (said.Kind, said.IsAboutWholeLoad));
    }

    [Theory]
    [InlineData(ProjectKind.Delivery, true, 0)]
    [InlineData(ProjectKind.Backlog, false, 1)]
    public async Task A_milestone_template_stays_one_except_in_a_Backlog(ProjectKind kind, bool isMilestone, int listed)
    {
        Crawl.OfferTaskTemplates("1001", ("8001", "Launch", """{"name":"Launch","task_resource_subtype":"milestone","relative_due_on":7}"""));
        await Crawl.CrawlAsync();
        await Crawl.ChooseKindAsync(SPRING, kind);

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        TaskTemplateTask task = Assert.Single((await TemplatesOf(db).SingleAsync(Ct)).Tasks);
        Assert.Equal((isMilestone, 5), (task.IsMilestone, task.DueAfter));
        Assert.Equal(listed, (await TemplateLossesAsync()).Count(loss => loss.Kind == ImportReportKind.TaskTemplateMilestoneDropped));
    }

    [Fact]
    public async Task A_trial_brings_only_the_templates_of_its_projects_and_they_go_with_it()
    {
        OfferInBoth();
        await Crawl.CrawlAsync();

        await Crawl.StartAsync(ImportLoadKind.Trial, SPRING);
        await Crawl.UntilLoadedAsync();
        Assert.Equal(["Poster"], await NamesAsync());

        await Crawl.Load.RemoveTrialAsync(Ct);
        Assert.Empty(await NamesAsync());
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task A_later_import_brings_the_templates_of_its_project()
    {
        OfferInBoth();
        await Crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await Crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);
        await IncludeOldSiteAsync(isIncluded: false);
        await Crawl.CrawlAgainAsync();
        await Crawl.LoadEverythingAsync();
        Assert.Equal(["Poster"], await NamesAsync());

        await IncludeOldSiteAsync(isIncluded: true);
        await Crawl.CrawlAgainAsync();
        await Crawl.StartAsync(ImportLoadKind.Project, OLD);
        await Crawl.UntilLoadedAsync();

        Assert.Equal(["Banner", "Poster"], await NamesAsync());
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.TaskTemplates.Select(template => template.ImportLoadId).Distinct().CountAsync(Ct));
    }

    [Fact]
    public async Task A_load_that_fails_removes_the_templates_it_added()
    {
        OfferInBoth();
        await Crawl.CrawlAsync();
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
            await db.RawItems.Where(item => item.Kind == RawItemKind.Project && item.Project!.Gid == "1002").ExecuteUpdateAsync(set => set.SetProperty(item => item.IsStored, false), Ct);

        await Crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);

        Assert.Equal(ImportLoadState.Failed, (await Crawl.UntilLoadedAsync()).Load!.State);
        await AssertNothingKeptAsync();
    }

    [Fact]
    public async Task A_plan_without_task_templates_imports_as_usual()
    {
        Crawl.Asana.Errors["task_templates/of/1001"] = HttpStatusCode.PaymentRequired;
        Crawl.Asana.Errors["task_templates/of/1002"] = HttpStatusCode.PaymentRequired;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Empty(await NamesAsync());
        Assert.Empty(await Crawl.LossesAsync());
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.Projects.CountAsync(Ct));
    }

    [Fact]
    public async Task Templates_Asana_does_not_show_and_those_past_the_most_a_project_keeps_are_listed()
    {
        Crawl.OfferTaskTemplates("1001", Enumerable.Range(1, TaskTemplate.MAX_PER_PROJECT + 2).Select(number => ($"{8000 + number}", $"Template {number:00}", BARE)).ToArray());
        Crawl.Asana.Errors["task_templates/8001"] = HttpStatusCode.NotFound;
        Crawl.Asana.Errors["task_templates/of/1002"] = HttpStatusCode.NotFound;
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        Assert.Equal(TaskTemplate.MAX_PER_PROJECT, (await NamesAsync()).Count);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        var left = await db.ImportReportEntries.Where(entry => entry.Kind == ImportReportKind.TaskTemplateUnavailable || entry.Kind == ImportReportKind.TaskTemplatesUnavailable || entry.Kind == ImportReportKind.TaskTemplatePastLimit)
            .OrderBy(entry => entry.SourceName).ThenBy(entry => entry.Template).Select(entry => new { entry.SourceName, entry.Kind, entry.Template }).ToListAsync(Ct);
        Assert.Equal([(OLD, ImportReportKind.TaskTemplatesUnavailable, null), (SPRING, ImportReportKind.TaskTemplateUnavailable, "Template 01"), (SPRING, ImportReportKind.TaskTemplatePastLimit, "Template 52")],
            left.Select(entry => (entry.SourceName, entry.Kind, entry.Template)));
    }

    [Fact]
    public async Task The_step_after_the_projects_lists_a_template_in_its_other_projects_and_reports_once_when_it_runs_again()
    {
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", """{"name":"Make a poster","memberships":[{"project":{"gid":"1002","name":"Old site"}},{"project":{"gid":"1099","name":"Lobby"}}]}"""));
        Crawl.OfferProjectTemplates(("501", "Art", """[{"gid":"9001","name":"Campaign"}]"""));
        long load = await Crawl.LoadProjectsAsync();
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        await Crawl.RunSliceAsync(load);
        await db.ImportLoads.ExecuteUpdateAsync(set => set.SetProperty(row => row.IsJoined, false), Ct);

        await Crawl.RunSliceAsync(load);

        Assert.Equal(1, await db.TaskTemplateTasks.SelectMany(task => task.Projects).CountAsync(Ct));
        Assert.Equal(1, await db.ImportReportEntries.CountAsync(entry => entry.Kind == ImportReportKind.TaskTemplateProjectDropped, Ct));
        Assert.Equal(1, await db.ImportReportEntries.CountAsync(entry => entry.Kind == ImportReportKind.ProjectTemplateLeftOut, Ct));
    }

    [Fact]
    public async Task A_link_to_an_imported_project_and_a_picture_in_a_description_become_a_Mention_and_the_file()
    {
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", """
            {"name":"Make a poster","description":"See https://app.asana.com/0/1002/list https://app.asana.com/app/asana/-/get_asset?asset_id=3001",
            "html_description":"<body>See https://app.asana.com/0/1002/list <img data-asana-gid=\"3001\"></body>",
            "attachments":[{"gid":"3001","name":"sketch.png","resource_subtype":"asana"}]}
            """));
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        TaskTemplateTask task = Assert.Single((await TemplatesOf(db).SingleAsync(Ct)).Tasks);
        long old = await db.Projects.Where(project => project.Name == OLD).Select(project => project.Id).SingleAsync(Ct);
        Assert.Contains($"[](hasana:project/{old})", task.Description);
        Assert.Contains($"{Assert.Single(task.Attachments).Id}", task.Description);
        Assert.DoesNotContain("asana.com", task.Description);
    }

    [Fact]
    public async Task A_template_makes_a_task_with_its_subtasks_for_the_people_of_the_project()
    {
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", """{"name":"Make a poster","relative_due_on":1,"subtasks":[{"name":"Print it"}]}"""));
        await Crawl.CrawlAsync();
        await Crawl.LoadEverythingAsync();
        ITaskTemplateService templates = Workspace.Server.Api<ITaskTemplateService>(Lead.Browser);
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        long project = await db.Projects.Where(row => row.Name == SPRING).Select(row => row.Id).SingleAsync(Ct);

        ProjectTaskTemplates shown = await templates.GetTemplatesAsync(project, Ct);

        Assert.Equal(["Poster"], shown.Templates.Select(template => template.Name));
        TaskFromTemplate made = await templates.CreateTaskAsync(new TaskFromTemplateForm { TemplateId = shown.Templates[0].Id, Name = "Spring poster" }, Ct);
        Assert.Equal(["Print it"], await db.Tasks.Where(task => task.ParentId == made.TaskId).Select(task => task.Name).ToListAsync(Ct));
    }

    private static IQueryable<TaskTemplate> TemplatesOf(HasanaDbContext db) => db.TaskTemplates.AsSplitQuery()
        .Include(template => template.Tasks).ThenInclude(task => task.Followers)
        .Include(template => template.Tasks).ThenInclude(task => task.Fields)
        .Include(template => template.Tasks).ThenInclude(task => task.Attachments);

    private void OfferInBoth()
    {
        Crawl.OfferTaskTemplates("1001", ("8001", "Poster", """{"name":"Make a poster","attachments":[{"gid":"3001","name":"sketch.png","resource_subtype":"asana"}]}"""));
        Crawl.OfferTaskTemplates("1002", ("8002", "Banner", BARE));
    }

    private async Task<long> TeamIdAsync(string name)
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == name).Select(team => team.Id).SingleAsync(Ct);
    }

    private async Task<IReadOnlyList<string>> NamesAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        return await db.TaskTemplates.OrderBy(template => template.Name).Select(template => template.Name).ToListAsync(Ct);
    }

    private async Task<IReadOnlyList<(ImportReportKind Kind, string? Template, string? Subject)>> TemplateLossesAsync() =>
        (await Crawl.LossesAsync()).Select(entry => (entry.Kind, entry.Template, entry.Subject)).ToList();

    private async Task AssertNothingKeptAsync()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();
        Assert.Equal((0, 0, 0, 0), (await db.TaskTemplates.IgnoreQueryFilters().CountAsync(Ct), await db.TaskTemplateTasks.IgnoreQueryFilters().CountAsync(Ct), await db.Attachments.IgnoreQueryFilters().CountAsync(Ct),
            await db.ImportReportEntries.CountAsync(Ct)));
    }
}
