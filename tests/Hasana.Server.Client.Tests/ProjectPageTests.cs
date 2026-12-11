using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectPageTests : LocalisedContextBase
{
    private readonly StubProjectService _projects = new();
    private readonly StubTaskService _tasks = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();

    public ProjectPageTests()
    {
        Services.AddSingleton<IProjectService>(_projects);
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
    }

    [Theory]
    [InlineData("en", "Owned by", "No section", "Add a task", "Add section")]
    [InlineData("ar", "يملكه", "بلا قسم", "إضافة مهمة", "إضافة قسم")]
    public void A_project_speaks_its_language(string code, string ownedBy, string noSection, string addTask, string addSection)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.StartsWith(ownedBy, page.Find("#owned-by").TextContent);
        Assert.Equal([noSection, "Polish"], page.FindAll("h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(addTask, page.Find("label[for=quick-add-none]").TextContent);
        Assert.Equal(addSection, page.Find("#add-section-form button[type=submit]").TextContent);
    }

    [Fact]
    public void The_project_shows_its_name_and_team_as_typed_and_its_tasks_in_order_with_their_status()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("Launch", page.Find("h1 bdi[dir=auto]").TextContent);
        Assert.Equal("Owned by الشخصيات", page.Find("#owned-by[dir=auto]").TextContent);
        Assert.Equal("Set up the rig", page.Find("#task-name-21").TextContent.Trim());
        Assert.Equal("In progress", page.Find("#task-21 .badge").TextContent);
        Assert.Equal("2 subtasks", page.Find("#task-21 .text-sm").TextContent);
        Assert.Equal("Review shots", page.Find("#tasks-31 #task-name-22").TextContent.Trim());
    }

    [Fact]
    public void An_empty_group_says_it_has_no_tasks()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { Sections = [new ProjectSectionView(null, null, [])] };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains("No tasks here.", page.Markup);
    }

    [Fact]
    public void An_empty_group_of_tasks_in_no_section_is_left_out_beside_named_sections()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with
        {
            Sections = [new ProjectSectionView(null, null, []), _projects.Launch.Sections[1]],
        };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["Polish"], page.FindAll("h2").Select(heading => heading.TextContent.Trim()));
        Assert.Empty(page.FindAll("#tasks-none, #quick-add-none"));
    }

    [Fact]
    public void A_new_project_with_no_sections_offers_its_add_task_row_without_a_section_heading()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { Sections = [new ProjectSectionView(null, null, [])] };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Empty(page.FindAll("h2"));
        Assert.NotNull(page.Find("#quick-add-none"));
    }

    [Fact]
    public void Ticking_a_task_closes_it_and_ticking_a_done_one_reopens_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-21 .check-circle").Click();

        Assert.Equal(WorkStatus.Done, Assert.Single(_tasks.Statuses).Status);
        Assert.Null(page.FindAll("#task-pane").FirstOrDefault());
    }

    [Fact]
    public void Choosing_a_filter_reads_the_project_again_with_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(["All tasks", "Open and recently closed"], page.FindAll("#task-filter option").Select(option => option.TextContent));

        page.Find("#task-filter").Change("1");

        Assert.Equal(TaskFilter.OpenAndRecentlyClosed, _projects.Queries[^1].Filter);
    }

    [Fact]
    public void A_project_that_does_not_exist_says_so()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, 999));

        Assert.Equal("This project does not exist.", page.Find("h1").TextContent.Trim());
    }

    [Fact]
    public void Quick_add_sends_the_name_into_the_section_and_clears_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#quick-add-31").Change("Grade the reel");
        page.Find("#quick-add-form-31").Submit();

        QuickAddForm sent = Assert.Single(_tasks.QuickAdds);
        Assert.Equal((StubProjectService.LAUNCH, (long?)StubProjectService.SECTION, "Grade the reel"), (sent.ProjectId, sent.SectionId, sent.Name));
        Assert.Equal(string.Empty, page.Find("#quick-add-31").GetAttribute("value"));
    }

    [Fact]
    public void Quick_add_in_the_group_with_no_section_sends_no_section()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#quick-add-none").Change("Grade the reel");
        page.Find("#quick-add-form-none").Submit();

        Assert.Null(Assert.Single(_tasks.QuickAdds).SectionId);
    }

    [Theory]
    [InlineData("en", "Enter the task's name, up to 500 characters.")]
    [InlineData("ar", "أدخل اسم المهمة في حدود 500 حرف.")]
    public void Quick_add_with_no_name_is_refused_before_anything_is_sent(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#quick-add-form-none").Submit();

        Assert.Empty(_tasks.QuickAdds);
        Assert.Equal(refusal, page.Find("#quick-add-none-refusal").TextContent);
    }

    [Fact]
    public void Adding_a_section_sends_its_name()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#section-name").Change("Later");
        page.Find("#add-section-form").Submit();

        NewSectionForm sent = Assert.Single(_projects.Sections);
        Assert.Equal((StubProjectService.LAUNCH, "Later"), (sent.ProjectId, sent.Name));
    }

    [Fact]
    public void Someone_who_may_not_change_the_project_sees_tasks_and_no_forms()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { CanEdit = false };
        _tasks.Tasks[StubProjectService.SETUP_TASK] = _tasks.Tasks[StubProjectService.SETUP_TASK] with { CanEdit = false };
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-name-21").Click();

        Assert.Empty(page.FindAll("form"));
        Assert.Empty(page.FindAll("#task-pane input"));
        Assert.Contains("<strong>hero</strong>", page.Find("#task-pane .task-description").InnerHtml);
        Assert.Empty(page.FindAll("#task-pane textarea"));
    }

    [Fact]
    public void Clicking_a_tasks_name_opens_the_pane_with_the_name_selected()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-name-21").Click();

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal(1, _elements.Selections);
    }

    [Fact]
    public void A_tasks_name_is_only_as_wide_as_its_words_so_the_rest_of_the_row_is_empty_space()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains("self-start", page.Find("#task-name-21").ClassList);
    }

    [Fact]
    public void Clicking_empty_row_space_only_opens_the_pane()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-21").Click();

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal(0, _elements.Selections);
    }

    [Theory]
    [InlineData("en", "Task", "Task name", "Description", "Status", "Subtasks", "Save task")]
    [InlineData("ar", "المهمة", "اسم المهمة", "الوصف", "الحالة", "المهام الفرعية", "حفظ المهمة")]
    public void The_pane_speaks_its_language(string code, string heading, string name, string description, string status, string subtasks, string save)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Equal(heading, page.Find("#task-pane h2").TextContent.Trim());
        Assert.Equal(name, page.Find("label[for=task-name]").TextContent);
        Assert.Equal(description, page.Find("#task-description-label").TextContent);
        Assert.Equal(status, page.Find("#task-pane .select .label").TextContent);
        Assert.Equal(subtasks, page.Find("#task-pane h3").TextContent.Trim());
        Assert.Equal(save, page.Find("#task-form button[type=submit]").TextContent);
    }

    [Fact]
    public void The_pane_offers_every_status_in_order()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Equal(
            ["To do", "In progress", "In review", "Awaiting decision", "Changes requested", "Review rejected", "Done", "Rejected"],
            page.FindAll("#task-status option").Select(option => option.TextContent));
    }

    [Fact]
    public void The_editor_is_a_text_box_holding_the_Markdown_and_every_format_is_offered()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Equal("Rig the **hero**", page.Find("#task-description").GetAttribute("value"));
        Assert.Equal("TEXTAREA", page.Find("#task-description").TagName);
        Assert.Equal(
            ["Bold", "Italic", "Strikethrough", "Link", "Heading", "Bulleted list", "Numbered list", "Quote", "Code"],
            page.FindAll("#task-description-toolbar button").Select(button => button.GetAttribute("aria-label")));
        Assert.All(page.FindAll("#task-description-toolbar button"), button =>
        {
            Assert.Equal(button.GetAttribute("aria-label"), button.GetAttribute("title"));
            Assert.NotNull(button.QuerySelector("svg.icon"));
        });
    }

    [Fact]
    public void A_format_button_applies_its_format_and_the_text_the_browser_answers_is_what_saves()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        _textArea.Answer = "Rig the *hero*";

        page.FindAll("#task-description-toolbar button")[1].Click();

        Assert.Equal("Rig the *hero*", page.Find("#task-description").GetAttribute("value"));
        page.Find("#task-form").Submit();
        Assert.Equal([EditorFormat.Italic], _textArea.Formats);
        Assert.Equal("Rig the *hero*", Assert.Single(_tasks.Edits).Description);
    }

    [Fact]
    public void A_format_the_browser_could_not_apply_leaves_the_text_alone()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.FindAll("#task-description-toolbar button")[0].Click();
        page.Find("#task-form").Submit();

        Assert.Equal("Rig the **hero**", Assert.Single(_tasks.Edits).Description);
    }

    [Fact]
    public void Saving_sends_the_name_and_what_was_typed_in_the_text_box()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-name").Change("Rig the hero");
        page.Find("#task-description").Input("New _words_ and <script>x</script>");
        page.Find("#task-form").Submit();

        TaskEditForm sent = Assert.Single(_tasks.Edits);
        Assert.Equal((StubProjectService.SETUP_TASK, "Rig the hero", "New _words_ and <script>x</script>"), (sent.TaskId, sent.Name, sent.Description));
    }

    [Fact]
    public void Preview_shows_what_the_server_renders_for_the_text_typed_so_far_and_Write_returns_to_the_text_box()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        page.Find("#task-description").Input("Typed **now**");

        page.Find("#task-description-preview").Click();

        Assert.Equal(["Typed **now**"], _tasks.Previews);
        Assert.Equal("<p>preview of Typed **now**</p>", page.Find("#task-description-rendered").InnerHtml);
        Assert.Empty(page.FindAll("textarea#task-description"));
        Assert.All(page.FindAll("#task-description-toolbar button"), button => Assert.True(button.HasAttribute("disabled")));

        page.Find("#task-description-write").Click();

        Assert.Equal("Typed **now**", page.Find("#task-description").GetAttribute("value"));
        Assert.Empty(page.FindAll("#task-description-rendered"));
    }

    [Fact]
    public void A_refused_preview_says_why_and_shows_no_html()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        _tasks.Refusal = Refusal.DescriptionTooLong;

        page.Find("#task-description-preview").Click();

        Assert.Empty(page.FindAll("#task-description-rendered"));
        Assert.NotEmpty(page.Find("#task-description-field [role=alert]").TextContent);
    }

    [Theory]
    [InlineData("en", "Write", "Preview")]
    [InlineData("ar", "كتابة", "معاينة")]
    public void The_Write_and_Preview_toggle_speaks_its_language(string code, string write, string preview)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Equal(write, page.Find("#task-description-write").TextContent);
        Assert.Equal(preview, page.Find("#task-description-preview").TextContent);
        Assert.Equal("true", page.Find("#task-description-write").GetAttribute("aria-pressed"));
        Assert.Equal("auto", page.Find("#task-description").GetAttribute("dir"));
    }

    [Fact]
    public void Saving_with_no_name_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-name").Change(string.Empty);
        page.Find("#task-form").Submit();

        Assert.Empty(_tasks.Edits);
        Assert.Equal("Enter the task's name, up to 500 characters.", page.Find("#task-name-refusal").TextContent);
    }

    [Fact]
    public void Choosing_a_status_sets_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-status").Change("6");

        TaskStatusForm sent = Assert.Single(_tasks.Statuses);
        Assert.Equal((StubProjectService.SETUP_TASK, WorkStatus.Done), (sent.TaskId, sent.Status));
    }

    [Fact]
    public void A_refused_status_shows_what_it_was_refused_for()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        _tasks.Refusal = Refusal.ProjectChangeNotAllowed;

        page.Find("#task-status").Change("6");

        Assert.Contains("Only the lead", page.Find("#task-pane [role=alert]").TextContent);
    }

    [Fact]
    public void The_pane_lists_subtasks_in_order_and_moving_one_sends_how_far()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        Assert.Equal(["Skeleton", "Skin weights"], page.FindAll("#subtasks li .subtask-name").Select(name => name.TextContent.Trim()));
        page.Find("#move-down-41").Click();
        page.Find("#move-up-42").Click();

        Assert.Equal([(41L, 1), (42L, -1)], _tasks.Moves.Select(move => (move.SubtaskId, move.Places)));
        Assert.Equal("Move Skeleton down", page.Find("#move-down-41").GetAttribute("aria-label"));
    }

    [Fact]
    public void Adding_a_subtask_sends_its_name_under_the_task()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#subtask-name").Change("Facial rig");
        page.Find("#subtask-form").Submit();

        NewSubtaskForm sent = Assert.Single(_tasks.Subtasks);
        Assert.Equal((StubProjectService.SETUP_TASK, "Facial rig"), (sent.ParentId, sent.Name));
    }

    [Fact]
    public void Opening_a_subtask_shows_the_task_it_belongs_to()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#subtask-open-41").Click();

        Assert.Equal("Skeleton", page.Find("#task-name").GetAttribute("value"));
        Assert.Equal("Subtask of Set up the rig", page.Find("#subtask-of").TextContent);
    }

    [Fact]
    public async Task A_subtask_pane_shows_its_parent_s_new_name_when_someone_else_renames_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        page.Find("#subtask-open-41").Click();
        Assert.Contains(new LiveItem(LiveItemKind.Task, 21), _feed.Watching);
        _tasks.Tasks[21] = _tasks.Tasks[21] with { Name = "Set up the new rig" };

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, 21)));

        Assert.Equal("Subtask of Set up the new rig", page.Find("#subtask-of").TextContent);
    }

    [Fact]
    public void Closing_the_pane_removes_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#close-task").Click();

        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_list_and_the_pane_fit_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        AssertFitsAPhone(page);

        Open(page, 21);

        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task A_task_added_by_someone_else_appears_in_the_list_without_reloading()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal([new LiveItem(LiveItemKind.Project, StubProjectService.LAUNCH)], _feed.Watching);
        _projects.Launch = _projects.Launch with
        {
            Sections = [new ProjectSectionView(null, null, [.. _projects.Launch.Sections[0].Tasks, new TaskRow(23, "Grade the reel", WorkStatus.ToDo, 0)]), _projects.Launch.Sections[1]],
        };

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, StubProjectService.LAUNCH)));

        Assert.Equal("Grade the reel", page.Find("#task-name-23").TextContent.Trim());
    }

    [Fact]
    public async Task A_subtask_added_by_someone_else_appears_in_the_open_pane_and_the_pane_is_watched_only_while_open()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        Assert.Contains(new LiveItem(LiveItemKind.Task, 21), _feed.Watching);
        _tasks.Tasks[21] = _tasks.Tasks[21] with { Subtasks = [.. _tasks.Tasks[21].Subtasks, new TaskRow(43, "Weight the paint", WorkStatus.ToDo, 0)] };

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, 21)));

        Assert.Equal("Weight the paint", page.Find("#subtask-open-43").TextContent.Trim());
        page.Find("#close-task").Click();
        Assert.DoesNotContain(new LiveItem(LiveItemKind.Task, 21), _feed.Watching);
    }

    [Fact]
    public async Task A_change_by_someone_else_updates_the_fields_untouched_but_keeps_what_is_being_typed()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        _tasks.Tasks[21] = _tasks.Tasks[21] with { Name = "Set up the new rig", Description = "Rig it" };

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, 21)));

        Assert.Equal(("Set up the new rig", "Rig it"), (page.Find("#task-name").GetAttribute("value"), page.Find("#task-description").GetAttribute("value")));
        page.Find("#task-name").Change("My own name");
        _tasks.Tasks[21] = _tasks.Tasks[21] with { Name = "Theirs again" };

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, 21)));

        Assert.Equal("My own name", page.Find("#task-name").GetAttribute("value"));
    }

    [Fact]
    public async Task Leaving_the_page_stops_watching()
    {
        UseLanguage("en");
        Show();

        await DisposeComponentsAsync();

        Assert.Empty(_feed.Watching);
    }

    private static void Open(IRenderedComponent<ProjectPage> page, long taskId) => page.Find($"#task-{taskId}").Click();

    private IRenderedComponent<ProjectPage> Show() =>
        Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, StubProjectService.LAUNCH));
}
