using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Sections;
using Hasana.Application.Intake;
using Hasana.Application.Activity;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectPageTests : LocalisedContextBase
{
    private readonly StubProjectService _projects = new();
    private readonly StubTaskService _tasks = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserDragging _dragging = new();
    private readonly StubTaskHomeService _homes = new();

    public ProjectPageTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        ComponentFactories.AddStub<ProjectTags>();
        Services.AddSingleton<IProjectService>(_projects);
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<ITaskHomeService>(_homes);
        Services.AddSingleton<ICustomFieldService>(new StubCustomFieldService());
        Services.AddSingleton<ITagService>(new StubTagService());
        Services.AddSingleton<IFollowerService>(new StubFollowerService());
        Services.AddSingleton<IIntakeService>(new StubIntakeService());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(new StubTaskActivityService());
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IWorkingCalendarService>(new StubWorkingCalendarService());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void An_address_naming_a_task_opens_its_pane_beside_the_list()
    {
        UseLanguage("en");

        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TaskPathOf(StubProjectService.LAUNCH, StubProjectService.REVIEW_TASK));

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, StubProjectService.LAUNCH));

        Assert.Contains("task-row-open", page.Find($"#task-{StubProjectService.REVIEW_TASK}").ClassName);
        Assert.Single(page.FindAll("#task-pane"));
    }

    [Fact]
    public void Closing_a_pane_the_address_opened_drops_the_task_from_the_address_so_the_pane_stays_shut_until_it_is_named_again()
    {
        UseLanguage("en");
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(ProjectLink.TaskPathOf(StubProjectService.LAUNCH, StubProjectService.REVIEW_TASK));
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, StubProjectService.LAUNCH));

        page.Find("#close-task").Click();

        Assert.Empty(page.FindAll("#task-pane"));
        Assert.DoesNotContain($"{ProjectLink.TASK_QUERY}=", navigation.Uri);
        navigation.NavigateTo(ProjectLink.TaskPathOf(StubProjectService.LAUNCH, StubProjectService.REVIEW_TASK));
        Assert.Single(page.FindAll("#task-pane"));
    }

    [Theory]
    [InlineData("en", "Owned by", "No section", "Add a task", "Add section")]
    [InlineData("ar", "يملكه", "بلا قسم", "إضافة مهمة", "إضافة قسم")]
    public void A_project_speaks_its_language(string code, string ownedBy, string noSection, string addTask, string addSection)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.StartsWith(ownedBy, page.Find("#owned-by").TextContent);
        Assert.Equal([noSection, "Polish"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));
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
        _projects.Launch = _projects.Launch with { Sections = [new SectionView(null, null, [])] };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains("No tasks here.", page.Markup);
    }

    [Fact]
    public void An_empty_group_of_tasks_in_no_section_is_left_out_beside_named_sections()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with
        {
            Sections = [new SectionView(null, null, []), _projects.Launch.Sections[1]],
        };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["Polish"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));
        Assert.Empty(page.FindAll("#tasks-none, #quick-add-none"));
    }

    [Fact]
    public void A_new_project_with_no_sections_offers_its_add_task_row_without_a_section_heading()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { Sections = [new SectionView(null, null, [])] };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Empty(page.FindAll("#task-list h2.section-title"));
        Assert.NotNull(page.Find("#quick-add-none"));
    }

    [Theory]
    [InlineData("en", WorkStatus.ToDo, WorkStatus.Done, "Set up the rig: To do. Mark done")]
    [InlineData("en", WorkStatus.InProgress, WorkStatus.Done, "Set up the rig: In progress. Mark done")]
    [InlineData("en", WorkStatus.Done, WorkStatus.ToDo, "Set up the rig: Done. Mark as to do")]
    [InlineData("ar", WorkStatus.ToDo, WorkStatus.Done, "Set up the rig: للتنفيذ. تعليمها كمنجزة")]
    [InlineData("ar", WorkStatus.Done, WorkStatus.ToDo, "Set up the rig: تم. إعادتها إلى التنفيذ")]
    public void The_checkbox_of_a_simple_task_names_its_status_and_one_click_opens_or_closes_it(string code, WorkStatus status, WorkStatus next, string name)
    {
        UseLanguage(code);
        ShowSetupAs(status);
        IRenderedComponent<ProjectPage> page = Show();
        IElement check = page.Find("#task-21 .check-circle");
        Assert.Equal(name, check.GetAttribute("aria-label"));
        Assert.Null(check.GetAttribute("aria-haspopup"));

        check.Click();

        Assert.Equal((StubProjectService.SETUP_TASK, next), (Assert.Single(_tasks.Statuses).TaskId, _tasks.Statuses[0].Status));
        Assert.Empty(page.FindAll("#status-menu-21, #task-pane"));
    }

    [Theory]
    [InlineData("en", WorkStatus.InReview, "Set up the rig: In review. Change status")]
    [InlineData("en", WorkStatus.AwaitingDecision, "Set up the rig: Awaiting decision. Change status")]
    [InlineData("en", WorkStatus.ChangesRequested, "Set up the rig: Changes requested. Change status")]
    [InlineData("en", WorkStatus.ReviewRejected, "Set up the rig: Review rejected. Change status")]
    [InlineData("en", WorkStatus.Approved, "Set up the rig: Approved. Change status")]
    [InlineData("en", WorkStatus.Rejected, "Set up the rig: Rejected. Change status")]
    [InlineData("ar", WorkStatus.Approved, "Set up the rig: معتمدة. تغيير الحالة")]
    public void The_checkbox_of_a_task_on_the_review_path_offers_every_status_and_changes_nothing_by_itself(string code, WorkStatus status, string name)
    {
        UseLanguage(code);
        ShowSetupAs(status);
        IRenderedComponent<ProjectPage> page = Show();
        IElement check = page.Find("#task-21 .check-circle");
        Assert.Equal((name, "true", "false"), (check.GetAttribute("aria-label"), check.GetAttribute("aria-haspopup"), check.GetAttribute("aria-expanded")));

        check.Click();

        Assert.Equal("true", page.Find("#task-21 .check-circle").GetAttribute("aria-expanded"));
        Assert.Equal(Enum.GetValues<WorkStatus>().Length, page.FindAll("#status-menu-21 button").Count);
        Assert.Equal($"status-21-{status}", Assert.Single(page.FindAll("#status-menu-21 [aria-current=true]")).Id);
        Assert.Empty(_tasks.Statuses);
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Theory]
    [InlineData("en", "To do")]
    [InlineData("ar", null)]
    public void Choosing_a_status_from_the_checkbox_menu_sets_it_and_closes_the_menu(string code, string? toDo)
    {
        UseLanguage(code);
        ShowSetupAs(WorkStatus.InReview);
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#task-21 .check-circle").Click();
        if (toDo is not null)
            Assert.Equal(toDo, page.Find("#status-21-ToDo").TextContent.Trim());

        page.Find("#status-21-Approved").Click();

        Assert.Equal((StubProjectService.SETUP_TASK, WorkStatus.Approved), (Assert.Single(_tasks.Statuses).TaskId, _tasks.Statuses[0].Status));
        Assert.Empty(page.FindAll("#status-menu-21, #task-pane"));
    }

    [Fact]
    public void Escape_closes_the_checkbox_menu_without_changing_the_status()
    {
        UseLanguage("en");
        ShowSetupAs(WorkStatus.InReview);
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#task-21 .check-circle").Click();

        page.Find("#status-menu-21").KeyDown(Key.Escape);

        Assert.Empty(page.FindAll("#status-menu-21"));
        Assert.Empty(_tasks.Statuses);
    }

    [Theory]
    [InlineData(WorkStatus.ToDo)]
    [InlineData(WorkStatus.InReview)]
    public void Someone_who_may_not_change_the_project_gets_a_disabled_checkbox_that_opens_nothing(WorkStatus status)
    {
        UseLanguage("en");
        ShowSetupAs(status);
        _projects.Launch = _projects.Launch with { CanEdit = false };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.True(page.Find("#task-21 .check-circle").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("#status-menu-21"));
    }

    [Fact]
    public void The_field_list_is_on_the_page_only_for_whoever_may_change_the_project()
    {
        UseLanguage("en");

        Assert.Equal(StubProjectService.LAUNCH, Show().FindComponent<Stub<ProjectFields>>().Instance.Parameters.Get(fields => fields.ProjectId));
        _projects.Launch = _projects.Launch with { CanEdit = false };

        Assert.Empty(Show().FindComponents<Stub<ProjectFields>>());
    }

    [Fact]
    public void The_tag_list_is_on_the_page_only_for_whoever_may_change_the_project()
    {
        UseLanguage("en");

        Assert.Equal(StubProjectService.LAUNCH, Show().FindComponent<Stub<ProjectTags>>().Instance.Parameters.Get(tags => tags.ProjectId));
        _projects.Launch = _projects.Launch with { CanEdit = false };

        Assert.Empty(Show().FindComponents<Stub<ProjectTags>>());
    }

    [Fact]
    public void Each_group_of_statuses_draws_its_own_checkbox_icon()
    {
        UseLanguage("en");
        WorkStatus[][] groups =
        [
            [WorkStatus.ToDo, WorkStatus.InProgress], [WorkStatus.InReview, WorkStatus.AwaitingDecision], [WorkStatus.ChangesRequested],
            [WorkStatus.ReviewRejected], [WorkStatus.Approved], [WorkStatus.Rejected],
        ];

        List<string[]> drawn = groups.Select(group => group.Select(status =>
        {
            ShowSetupAs(status);
            return Show().Find("#task-21 .check-circle svg").InnerHtml;
        }).Distinct().ToArray()).ToList();

        Assert.All(drawn, icons => Assert.Single(icons));
        Assert.Equal(groups.Length, drawn.Select(icons => icons[0]).Distinct().Count());
    }

    [Theory]
    [InlineData("en", new[] { "Incomplete tasks", "Incomplete and recently completed", "Completed tasks", "All tasks" })]
    [InlineData("ar", new[] { "المهام غير المكتملة", "غير المكتملة والمكتملة حديثًا", "المهام المكتملة", "كل المهام" })]
    public void The_completion_filter_offers_its_four_modes_and_choosing_one_reads_the_project_again_with_it(string code, string[] words)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        Assert.Equal(words, page.FindAll("#task-filter input").Select(option => option.GetAttribute("aria-label")));

        foreach (TaskFilter filter in new[] { TaskFilter.Incomplete, TaskFilter.OpenAndRecentlyClosed, TaskFilter.CompletedOnly, TaskFilter.All })
        {
            page.Find($"#task-filter-{filter}").Change("on");

            Assert.Equal(filter, _projects.Queries[^1].Filter);
        }
    }

    [Fact]
    public void The_completion_window_is_offered_only_by_the_modes_that_use_it_and_asks_for_its_days_or_date()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        Assert.Empty(page.FindAll("#completion-window-days"));

        page.Find("#task-filter-OpenAndRecentlyClosed").Change("on");
        Assert.Equal(["7 days", "14 days", "30 days", "90 days", "Custom"], page.FindAll("#completion-window-days input").Select(option => option.GetAttribute("aria-label")));
        page.Find("#completion-window-days-30").Change("on");
        Assert.Equal((TaskFilter.OpenAndRecentlyClosed, 30, null), (_projects.Queries[^1].Filter, _projects.Queries[^1].WindowDays, _projects.Queries[^1].Since));

        page.Find("#completion-since").Click();
        page.Find("[data-date='2026-12-02']").Click();
        Assert.Equal(new DateOnly(2026, 12, 2), _projects.Queries[^1].Since);

        page.Find("#completion-since-clear").Click();
        Assert.Null(_projects.Queries[^1].Since);

        page.Find("#task-filter-All").Change("on");
        Assert.Empty(page.FindAll("#completion-window-days"));
        Assert.Empty(page.FindAll("#completion-since"));
    }

    [Theory]
    [InlineData("en", "Custom", "Number of days")]
    [InlineData("ar", "مخصص", "عدد الأيام")]
    public void A_custom_window_asks_for_its_days_and_reads_the_project_again_with_them(string code, string custom, string label)
    {
        UseLanguage(code);
        _projects.Launch = _projects.Launch with { Filter = TaskFilter.OpenAndRecentlyClosed };
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        Assert.Empty(page.FindAll("#completion-window-custom"));
        Assert.Equal(custom, page.FindAll("#completion-window-days input")[^1].GetAttribute("aria-label"));
        int reads = _projects.Queries.Count;

        page.Find("#completion-window-days-custom").Change("on");
        Assert.Equal(reads, _projects.Queries.Count);
        Assert.Equal(label, page.Find("label[for=completion-window-custom]").TextContent);
        page.Find("#completion-window-custom").Change("45");
        page.Find("#completion-window-form").Submit();

        Assert.Equal(45, _projects.Queries[^1].WindowDays);
        Assert.True(page.Find("#completion-window-days-custom").HasAttribute("checked"));
        page.Find("#completion-window-days-7").Change("on");
        Assert.Equal(7, _projects.Queries[^1].WindowDays);
        Assert.Empty(page.FindAll("#completion-window-custom"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("")]
    [InlineData("2.5")]
    [InlineData("99999999999")]
    public void A_custom_window_that_is_not_a_whole_number_of_days_is_refused_and_leaves_the_page_as_it_was(string typed)
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { Filter = TaskFilter.OpenAndRecentlyClosed };
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        page.Find("#completion-window-days-custom").Change("on");
        int reads = _projects.Queries.Count;

        page.Find("#completion-window-custom").Change(typed);
        page.Find("#completion-window-form").Submit();

        Assert.Contains("Use a whole number of days, at least 1.", page.Find("#completion-window-form").TextContent);
        Assert.Equal(reads, _projects.Queries.Count);
        Assert.Equal("Set up the rig", page.Find("#task-name-21").TextContent.Trim());
    }

    [Fact]
    public void A_window_that_is_not_a_preset_shows_as_a_custom_one_with_its_days()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { Filter = TaskFilter.OpenAndRecentlyClosed, WindowDays = 21 };

        IRenderedComponent<ProjectPage> page = OpenFilter(Show());

        Assert.True(page.Find("#completion-window-days-custom").HasAttribute("checked"));
        Assert.Equal("21", page.Find("#completion-window-custom").GetAttribute("value"));
    }

    [Fact]
    public void Closed_tasks_are_dimmed_in_the_list()
    {
        UseLanguage("en");
        _projects.Launch = _projects.LaunchWithClosedTasks;

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["task-23", "task-24"], page.FindAll(".task-done").Select(row => row.Id));
    }

    [Fact]
    public void Grouping_under_Done_moves_the_closed_tasks_of_every_section_into_one_Done_group()
    {
        UseLanguage("en");
        _projects.Launch = _projects.LaunchWithClosedTasks;
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(["No section", "Polish"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));

        OpenFilter(page).Find("#group-done").Change(true);

        Assert.Equal(["No section", "Polish", "Done"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["task-23", "task-24"], page.FindAll("#tasks-done li").Select(row => row.Id));
        Assert.Equal(["task-21"], page.FindAll("#tasks-none li").Select(row => row.Id));
        Assert.Equal(["task-22"], page.FindAll($"#tasks-{StubProjectService.SECTION} li").Select(row => row.Id));
        Assert.Empty(page.FindAll("#quick-add-done"));

        page.Find("#group-done").Change(false);

        Assert.Equal(["No section", "Polish"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));
    }

    [Fact]
    public void Grouping_under_Done_adds_no_group_when_nothing_is_closed()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        OpenFilter(page).Find("#group-done").Change(true);

        Assert.Equal(["No section", "Polish"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));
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
    public void Someone_who_may_not_change_the_project_sees_tasks_and_only_a_comment_form()
    {
        UseLanguage("en");
        _projects.Rules = _projects.Rules with { CanEdit = false };
        _projects.Launch = _projects.Launch with { CanEdit = false };
        _tasks.Tasks[StubProjectService.SETUP_TASK] = _tasks.Tasks[StubProjectService.SETUP_TASK] with { CanEdit = false, CanAddToProject = false };
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-name-21").Click();

        Assert.Equal(["comment-form", "comment-attach-link-form"], page.FindAll("form[id]").Select(form => form.Id));
        Assert.Empty(page.FindAll("#task-pane input:not([type=radio]):not([id^=comment-attach])"));
        Assert.Contains("<strong>hero</strong>", page.Find("#task-pane .task-description").InnerHtml);
        Assert.Equal(["comment-body"], page.FindAll("#task-pane textarea").Select(box => box.Id));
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
        Assert.Equal(status, page.FindAll("#task-pane h3")[0].TextContent.Trim());
        Assert.Equal(subtasks, page.Find("#subtasks-section h3").TextContent.Trim());
        Assert.Equal(save, page.Find("#task-form button[type=submit]").TextContent);
    }

    [Fact]
    public void The_pane_offers_every_status_in_order()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);
        page.Find("#task-status").Click();

        Assert.Equal(
            ["To do", "In progress", "In review", "Awaiting decision", "Changes requested", "Review rejected", "Done", "Approved", "Rejected"],
            page.FindAll("#picker-status-menu-21 button").Select(option => option.TextContent.Trim()));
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
        Assert.Equal("Rig the *hero*", Assert.Single(_tasks.Descriptions).Description);
    }

    [Fact]
    public void A_format_the_browser_could_not_apply_leaves_the_text_alone()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.FindAll("#task-description-toolbar button")[0].Click();
        page.Find("#task-form").Submit();

        Assert.Equal("Rig the **hero**", Assert.Single(_tasks.Descriptions).Description);
    }

    [Fact]
    public void Saving_the_name_leaves_the_description_being_typed_and_each_is_sent_by_its_own_form()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-name").Change("Rig the hero");
        page.Find("#task-description").Input("New _words_ and <script>x</script>");
        page.Find("#task-name-form").Submit();
        page.Find("#task-form").Submit();

        TaskRenameForm renamed = Assert.Single(_tasks.Renames);
        Assert.Equal((StubProjectService.SETUP_TASK, "Rig the hero"), (renamed.TaskId, renamed.Name));
        TaskDescriptionForm described = Assert.Single(_tasks.Descriptions);
        Assert.Equal((StubProjectService.SETUP_TASK, "New _words_ and <script>x</script>"), (described.TaskId, described.Description));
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
        page.Find("#task-name-form").Submit();

        Assert.Empty(_tasks.Renames);
        Assert.Equal("Enter the task's name, up to 500 characters.", page.Find("#task-name-refusal").TextContent);
    }

    [Fact]
    public void Choosing_a_status_sets_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-status").Click();
        page.Find("#picker-status-21-Done").Click();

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

        page.Find("#task-status").Click();
        page.Find("#picker-status-21-Done").Click();

        Assert.Contains("Only the lead", page.Find("#task-pane [role=alert]").TextContent);
    }

    [Fact]
    public void The_pane_offers_the_assignable_people_and_choosing_one_assigns_them()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        Assert.Equal(["Unassigned", "Huda Karim", "Mona Al-Saud"], page.FindAll("#task-assignee option").Select(option => option.TextContent));
        page.Find("#task-assignee").Change("1");

        AssignTaskForm sent = Assert.Single(_tasks.Assignments);
        Assert.Equal((StubProjectService.SETUP_TASK, 7L), (sent.TaskId, sent.PersonId));
        Assert.Equal(["Huda Karim", "Mona Al-Saud"], page.FindAll("#task-assignee option").Select(option => option.TextContent));
    }

    [Fact]
    public void A_refused_assignment_shows_what_it_was_refused_for()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        _tasks.Refusal = Refusal.AssignmentNotAllowed;

        page.Find("#task-assignee").Change("1");

        Assert.Contains("lead-only", page.Find("#task-pane [role=alert]").TextContent);
    }

    [Theory]
    [InlineData("en", "Assignee", "Unassigned")]
    [InlineData("ar", "المُسنَد إليه", "غير مُسنَد")]
    public void Someone_who_may_not_assign_sees_the_assignee_without_a_picker(string code, string label, string nobody)
    {
        UseLanguage(code);
        _tasks.Tasks[StubProjectService.SETUP_TASK] = _tasks.Tasks[StubProjectService.SETUP_TASK] with { CanAssign = false };
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Empty(page.FindAll("select#task-assignee"));
        Assert.Equal((label, nobody), (page.FindAll("#task-pane h3")[1].TextContent.Trim(), page.Find("p#task-assignee").TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Assignee")]
    [InlineData("ar", "المُسنَد إليه")]
    public void The_assignee_picker_speaks_its_language(string code, string label)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Equal(label, page.Find("label.select:has(#task-assignee) .label").TextContent);
    }

    [Fact]
    public async Task The_pane_lists_subtasks_in_order_and_a_drop_or_an_arrow_key_on_a_handle_sends_where_one_moved()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        Assert.Equal(["Skeleton", "Skin weights"], page.FindAll("#subtasks li .subtask-name").Select(name => name.TextContent.Trim()));
        Assert.Equal("Move Skeleton. Drag it, or press the up and down arrow keys.", page.Find("#subtask-handle-41").GetAttribute("aria-label"));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(41, null, 2)));
        page.Find("#subtask-handle-41").KeyDown(Key.Down);
        page.Find("#subtask-handle-42").KeyDown(Key.Up);
        page.Find("#subtask-handle-41").KeyDown(Key.Up);

        Assert.Equal([(41L, (long?)42L, true), (41L, 42L, true), (42L, 41L, false)], _tasks.Moves.Select(move => (move.SubtaskId, move.NeighbourId, move.IsAfterNeighbour)));
    }

    [Fact]
    public async Task A_row_of_the_list_is_dragged_by_its_handle_to_a_place_in_any_section()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(["", "31"], page.FindAll("#task-list [data-drop-list]").Select(list => list.GetAttribute("data-section-id") ?? string.Empty));
        Assert.Equal(2, page.FindAll("#task-list .task-item [data-drag-handle]").Count);

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(21, StubProjectService.SECTION, 2)));

        MoveTaskForm sent = Assert.Single(_homes.Moves);
        Assert.Equal((21L, (long?)StubProjectService.SECTION, (long?)22, true), (sent.TaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour));
    }

    [Fact]
    public void Arrow_keys_on_a_handle_move_a_task_into_the_next_section_and_stop_at_the_ends()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-handle-21").KeyDown(Key.Up);
        Assert.Empty(_homes.Moves);
        page.Find("#task-handle-21").KeyDown(Key.Down);

        MoveTaskForm sent = Assert.Single(_homes.Moves);
        Assert.Equal((21L, (long?)StubProjectService.SECTION, (long?)22, false), (sent.TaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour));
    }

    [Theory]
    [InlineData("en", "Subtasks of Set up the rig")]
    [InlineData("ar", "المهام الفرعية لـ Set up the rig")]
    public void A_task_with_subtasks_unfolds_them_one_level_in_the_list(string code, string name)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Empty(page.FindAll("#task-expand-22"));
        Assert.Equal((name, "false"), (page.Find("#task-expand-21").GetAttribute("aria-label"), page.Find("#task-expand-21").GetAttribute("aria-expanded")));

        page.Find("#task-expand-21").Click();

        Assert.Equal(["task-41", "task-42"], page.FindAll("#task-21-subtasks > li").Select(row => row.Id));
        Assert.Empty(page.FindAll("#task-21-subtasks .expand-button, #task-21-subtasks .drag-handle, #task-pane"));
        page.Find("#task-41").Click();
        Assert.Equal("Skeleton", page.Find("#task-pane #task-name").GetAttribute("value"));
        page.Find("#task-expand-21").Click();
        Assert.Empty(page.FindAll("#task-21-subtasks"));
    }

    [Fact]
    public void The_parent_named_in_a_subtasks_pane_opens_the_parent()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        page.Find("#subtask-open-41").Click();

        page.Find("#subtask-of").Click();

        Assert.Equal("Set up the rig", page.Find("#task-name").GetAttribute("value"));
        Assert.Empty(page.FindAll("#subtask-of"));
    }

    [Fact]
    public void A_subtasks_checkbox_marks_that_subtask_done()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#subtask-check-42").Click();

        TaskStatusForm sent = Assert.Single(_tasks.Statuses);
        Assert.Equal((42L, WorkStatus.Done), (sent.TaskId, sent.Status));
    }

    [Fact]
    public void Clicking_outside_an_open_status_menu_closes_it()
    {
        UseLanguage("en");
        _projects.Launch = _projects.Launch with { Sections = [new SectionView(null, null, [new TaskRow(21, "Set up the rig", WorkStatus.InReview, 0)])] };
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#task-21 .check-circle").Click();

        page.Find("#task-21 button.fixed").Click();

        Assert.Empty(page.FindAll("#status-menu-21, #task-pane"));
    }

    [Fact]
    public void A_pasted_line_break_in_a_task_name_becomes_a_space()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-name").Change("Set up\nthe rig");

        Assert.Equal("Set up the rig", page.Find("#task-name").GetAttribute("value"));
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
        Assert.Equal("Subtask of Set up the rig", page.Find("#subtask-of").TextContent.Trim());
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

        Assert.Equal("Subtask of Set up the new rig", page.Find("#subtask-of").TextContent.Trim());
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

    [Theory]
    [InlineData("en", "People with access", "Add to project")]
    [InlineData("ar", "أصحاب الوصول", "إضافة إلى المشروع")]
    public void A_private_project_lists_its_members_and_offers_adding_only_people_who_are_not_members(string code, string heading, string add)
    {
        UseLanguage(code);
        MakeLaunchPrivate();
        _projects.Members.Add(new ProjectMemberSummary(StubTeamService.SAAD.Id, StubTeamService.SAAD.Name));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(heading, page.Find("#project-members-section h2").TextContent.Trim());
        Assert.Equal([StubTeamService.SAAD.Name], page.FindAll("#project-members li bdi").Select(name => name.TextContent));
        Assert.Equal(add, page.Find("#add-project-member-form button[type=submit]").TextContent);
        Assert.Equal(2, page.Find("#new-project-member").QuerySelectorAll("option").Length - 1);
        Assert.DoesNotContain(StubTeamService.SAAD.Email, page.Find("#new-project-member").InnerHtml);
    }

    [Theory]
    [InlineData("en", "Visibility", "Public to the workspace", "Private")]
    [InlineData("ar", "الرؤية", "عام لمساحة العمل", "خاص")]
    public void An_editor_changes_the_visibility_of_a_project(string code, string label, string publicText, string privateText)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal([publicText, privateText], page.FindAll("#project-visibility option").Select(option => option.TextContent));
        Assert.Equal(label, page.Find("label:has(#project-visibility) .label").TextContent);

        page.Find("#project-visibility").Change("1");

        Assert.Equal((StubProjectService.LAUNCH, ProjectVisibility.Private), (_projects.VisibilityChanges.Single().ProjectId, _projects.VisibilityChanges.Single().Visibility));
    }

    [Fact]
    public void Someone_who_cannot_edit_cannot_change_the_visibility()
    {
        MakeLaunchPrivate(canEdit: false);

        Assert.Empty(Show().FindAll("#project-visibility"));
    }

    [Fact]
    public void A_public_project_has_no_member_list() => Assert.Empty(Show().FindAll("#project-members-section"));

    [Fact]
    public void An_editor_adds_and_removes_members()
    {
        UseLanguage("en");
        MakeLaunchPrivate();
        _projects.Members.Add(new ProjectMemberSummary(StubTeamService.SAAD.Id, StubTeamService.SAAD.Name));
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#new-project-member").Change("1");
        page.Find("#add-project-member-form").Submit();
        page.Find($"#remove-project-member-{StubTeamService.SAAD.Id}").Click();

        Assert.Equal((StubProjectService.LAUNCH, StubTeamService.HUDA.Id), (_projects.Added.Single().ProjectId, _projects.Added.Single().PersonId));
        Assert.Equal([StubTeamService.SAAD.Id], _projects.Removed);
        Assert.Equal("Remove Saad Al-Qahtani", page.Find($"#remove-project-member-{StubTeamService.SAAD.Id}").GetAttribute("aria-label"));
    }

    [Fact]
    public void Someone_who_cannot_edit_sees_the_members_without_controls()
    {
        UseLanguage("en");
        MakeLaunchPrivate(canEdit: false);
        _projects.Members.Add(new ProjectMemberSummary(StubTeamService.SAAD.Id, StubTeamService.SAAD.Name));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Single(page.FindAll("#project-members li"));
        Assert.Empty(page.FindAll("#project-members button"));
        Assert.Empty(page.FindAll("#add-project-member-form"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_member_list_fits_a_phone(string code)
    {
        UseLanguage(code);
        MakeLaunchPrivate();
        _projects.Members.Add(new ProjectMemberSummary(StubTeamService.SAAD.Id, StubTeamService.SAAD.Name));

        AssertFitsAPhone(Show());
    }

    [Fact]
    public async Task A_task_added_by_someone_else_appears_in_the_list_without_reloading()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal([new LiveItem(LiveItemKind.Project, StubProjectService.LAUNCH)], _feed.Watching);
        _projects.Launch = _projects.Launch with
        {
            Sections = [new SectionView(null, null, [.. _projects.Launch.Sections[0].Tasks, new TaskRow(23, "Grade the reel", WorkStatus.ToDo, 0)]), _projects.Launch.Sections[1]],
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
        _tasks.Tasks[21] = _tasks.Tasks[21] with { SubtaskSections = [new SectionView(null, null, [.. _tasks.Tasks[21].Subtasks, new TaskRow(43, "Weight the paint", WorkStatus.ToDo, 0)])] };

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

    [Theory]
    [InlineData("en", "Needs reassignment")]
    [InlineData("ar", "بحاجة إلى إعادة إسناد")]
    public void A_row_of_a_task_to_reassign_says_so(string code, string flag)
    {
        UseLanguage(code);
        _projects.Launch = _projects.Launch with { Sections = [new SectionView(null, null, [new TaskRow(21, "Set up the rig", WorkStatus.ToDo, 0, IsToReassign: true)])] };

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(flag, page.Find("#task-21 .reassign-flag").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This project does not exist.")]
    [InlineData("ar", "هذا المشروع غير موجود.")]
    public async Task Losing_sight_of_a_project_shows_not_found(string code, string notFound)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        _projects.IsMissing = true;

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, StubProjectService.LAUNCH)));

        Assert.Equal(notFound, page.Find("h1").TextContent.Trim());
        Assert.Empty(page.FindAll("#task-list, #owned-by"));
        AssertFitsAPhone(page);
    }

    private void ShowSetupAs(WorkStatus status) =>
        _projects.Launch = _projects.Launch with
        {
            Sections = [new SectionView(null, null, [new TaskRow(StubProjectService.SETUP_TASK, "Set up the rig", status, 0)])],
        };

    private void MakeLaunchPrivate(bool canEdit = true) =>
        _projects.Launch = _projects.Launch with { Visibility = ProjectVisibility.Private, CanEdit = canEdit };

    private static void Open(IRenderedComponent<ProjectPage> page, long taskId) => page.Find($"#task-{taskId}").Click();

    private static IRenderedComponent<ProjectPage> OpenFilter(IRenderedComponent<ProjectPage> page)
    {
        page.Find("#filter-menu").Click();
        return page;
    }

    private IRenderedComponent<ProjectPage> Show() =>
        Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, StubProjectService.LAUNCH));
}
