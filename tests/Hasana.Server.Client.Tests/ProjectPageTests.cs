using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Sections;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectPageTests : LocalisedContextBase
{
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserDragging _dragging = new();

    public ProjectPageTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
    }

    [Fact]
    public void An_address_naming_a_task_opens_its_pane_beside_the_list()
    {
        UseLanguage("en");

        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, DefaultServerAnswers.REVIEW_TASK));

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        Assert.Contains("task-row-open", page.Find($"#task-{DefaultServerAnswers.REVIEW_TASK}").ClassName);
        Assert.Single(page.FindAll("#task-pane"));
    }

    [Fact]
    public void Closing_a_pane_the_address_opened_drops_the_task_from_the_address_so_the_pane_stays_shut_until_it_is_named_again()
    {
        UseLanguage("en");
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, DefaultServerAnswers.REVIEW_TASK));
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        page.Find("#close-task").Click();

        Assert.Empty(page.FindAll("#task-pane"));
        Assert.DoesNotContain($"{ProjectLink.TASK_QUERY}=", navigation.Uri);
        navigation.NavigateTo(ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, DefaultServerAnswers.REVIEW_TASK));
        Assert.Single(page.FindAll("#task-pane"));
    }

    [Theory]
    [InlineData("en", "Owning team", "No section", "Add a task", "Add section")]
    [InlineData("ar", "الفريق المالك", "بلا قسم", "إضافة مهمة", "إضافة قسم")]
    public void A_project_speaks_its_language(string code, string owningTeam, string noSection, string addTask, string addSection)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains(owningTeam, page.Find("#owned-by").GetAttribute("aria-label"));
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
        Assert.Equal("الشخصيات", page.Find("#owned-by bdi[dir=auto]").TextContent);
        Assert.Equal("Set up the rig", page.Find("#task-name-21").TextContent.Trim());
        Assert.Equal("In progress", page.Find("#task-21 .badge").TextContent);
        Assert.Equal("2 subtasks", page.Find("#task-21 .subtask-count-words").TextContent);
        Assert.Equal("2", page.Find("#task-21 .subtask-count-short[aria-hidden=true]").TextContent);
        Assert.Equal("Review shots", page.Find("#tasks-31 #task-name-22").TextContent.Trim());
    }

    [Fact]
    public void An_empty_group_says_it_has_no_tasks()
    {
        UseLanguage("en");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [])] });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains("No tasks here.", page.Markup);
    }

    [Fact]
    public void An_empty_group_of_tasks_in_no_section_is_left_out_beside_named_sections()
    {
        UseLanguage("en");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, []), DefaultServerAnswers.LAUNCH_DETAIL.Sections[1]],
        });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["Polish"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));
        Assert.Empty(page.FindAll("#tasks-none, #quick-add-none"));
    }

    [Fact]
    public void A_new_project_with_no_sections_offers_its_add_task_row_without_a_section_heading()
    {
        UseLanguage("en");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [])] });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Empty(page.FindAll("#task-list h2.section-title"));
        Assert.NotNull(page.Find("#quick-add-none"));
    }

    [Theory]
    [InlineData("en", WorkStatus.ToDo, WorkStatus.Done, "\u2068Set up the rig\u2069: To do. Mark done")]
    [InlineData("en", WorkStatus.InProgress, WorkStatus.Done, "\u2068Set up the rig\u2069: In progress. Mark done")]
    [InlineData("en", WorkStatus.Done, WorkStatus.ToDo, "\u2068Set up the rig\u2069: Done. Mark as to do")]
    [InlineData("ar", WorkStatus.ToDo, WorkStatus.Done, "\u2068Set up the rig\u2069: للتنفيذ. تعليمها كمنجزة")]
    [InlineData("ar", WorkStatus.Done, WorkStatus.ToDo, "\u2068Set up the rig\u2069: تم. إعادتها إلى التنفيذ")]
    public void The_checkbox_of_a_simple_task_names_its_status_and_one_click_marks_it_done_or_to_do(string code, WorkStatus status, WorkStatus next, string name)
    {
        UseLanguage(code);
        ShowSetupAs(status);
        IRenderedComponent<ProjectPage> page = Show();
        IElement check = page.Find("#task-21 .check-circle");
        Assert.Equal(name, check.GetAttribute("aria-label"));

        check.Click();

        TaskStatusForm statusSent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, next), (statusSent.TaskId, statusSent.Status));
        Assert.Empty(page.FindAll("#status-menu-21, #task-pane"));
    }

    [Theory]
    [InlineData("en", WorkStatus.InReview, "\u2068Set up the rig\u2069: In review")]
    [InlineData("en", WorkStatus.AwaitingDecision, "\u2068Set up the rig\u2069: Awaiting decision")]
    [InlineData("en", WorkStatus.ChangesRequested, "\u2068Set up the rig\u2069: Changes requested")]
    [InlineData("en", WorkStatus.ReviewRejected, "\u2068Set up the rig\u2069: Review rejected")]
    [InlineData("en", WorkStatus.Approved, "\u2068Set up the rig\u2069: Approved")]
    [InlineData("en", WorkStatus.Rejected, "\u2068Set up the rig\u2069: Rejected")]
    [InlineData("ar", WorkStatus.Approved, "\u2068Set up the rig\u2069: معتمدة")]
    public void The_checkbox_of_a_task_on_the_review_path_only_shows_its_status_and_cannot_be_clicked(string code, WorkStatus status, string name)
    {
        UseLanguage(code);
        ShowSetupAs(status);
        IRenderedComponent<ProjectPage> page = Show();
        IElement check = page.Find("#task-21 .check-circle");

        Assert.Equal((name, true), (check.GetAttribute("aria-label"), check.HasAttribute("aria-disabled")));
        Assert.Empty(page.FindAll("#status-menu-21"));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
    }

    [Fact]
    public void The_checkbox_of_a_task_with_a_review_cannot_be_clicked_whatever_its_status()
    {
        UseLanguage("en");
        ShowSetupAs(WorkStatus.InProgress);
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [new TaskRow(DefaultServerAnswers.SETUP_TASK, "Set up the rig", WorkStatus.InProgress, 0, IsReviewed: true)])] });

        Assert.True(Show().Find("#task-21 .check-circle").HasAttribute("aria-disabled"));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo)]
    [InlineData(WorkStatus.InReview)]
    public void Someone_who_may_not_change_the_project_gets_a_disabled_checkbox_that_opens_nothing(WorkStatus status)
    {
        UseLanguage("en");
        ShowSetupAs(status);
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false, Sections = [new SectionView(null, null, [new TaskRow(DefaultServerAnswers.SETUP_TASK, "Set up the rig", status, 0)])] });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.True(page.Find("#task-21 .check-circle").HasAttribute("aria-disabled"));
        Assert.Empty(page.FindAll("#status-menu-21"));
    }

    [Theory]
    [InlineData("en", "Project settings")]
    [InlineData("ar", "إعدادات المشروع")]
    public void Every_reader_opens_the_project_settings_from_the_more_actions_menu_and_the_page_holds_none_of_them(string code, string label)
    {
        UseLanguage(code);
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false });

        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-actions-button").Click();

        Assert.Equal(label, page.Find("#project-settings").TextContent.Trim());
        Assert.Equal($"/projects/{DefaultServerAnswers.LAUNCH}/settings", page.Find("#project-settings").GetAttribute("href"));
        Assert.Empty(page.FindAll("#project-visibility, #delete-project, #review-rules-section, #project-fields-section, #project-tags-section"));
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
    public void The_completion_filter_offers_its_four_modes_and_choosing_one_reads_the_project_again_with_it_or_with_none_for_its_own(string code, string[] words)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        Assert.Equal(words, page.FindAll("#task-filter input").Select(option => option.GetAttribute("aria-label")));

        foreach (TaskFilter filter in new[] { TaskFilter.Incomplete, TaskFilter.OpenAndRecentlyClosed, TaskFilter.CompletedOnly, TaskFilter.All })
        {
            page.Find($"#task-filter-{filter}").Change("on");

            Assert.Equal(filter == TaskFilter.All ? null : filter, Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1].Filter);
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
        ProjectQuery lastQuery = Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1];
        Assert.Equal((TaskFilter.OpenAndRecentlyClosed, 30, null), (lastQuery.Filter, lastQuery.WindowDays, lastQuery.Since));

        page.Find("#completion-since").Click();
        page.Find("[data-date='2026-12-02']").Click();
        Assert.Equal(new DateOnly(2026, 12, 2), Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1].Since);

        page.Find("#completion-since-clear").Click();
        Assert.Null(Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1].Since);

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
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Filter = TaskFilter.OpenAndRecentlyClosed });
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        Assert.Empty(page.FindAll("#completion-window-custom"));
        Assert.Equal(custom, page.FindAll("#completion-window-days input")[^1].GetAttribute("aria-label"));
        int reads = Server.CallsTo<IProjectService>(service => service.GetProjectAsync(default!, default)).Count;

        page.Find("#completion-window-days-custom").Change("on");
        Assert.Equal(reads, Server.CallsTo<IProjectService>(service => service.GetProjectAsync(default!, default)).Count);
        Assert.Equal(label, page.Find("label[for=completion-window-custom]").TextContent);
        page.Find("#completion-window-custom").Change("45");
        page.Find("#completion-window-form").Submit();

        Assert.Equal(45, Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1].WindowDays);
        Assert.True(page.Find("#completion-window-days-custom").HasAttribute("checked"));
        page.Find("#completion-window-days-7").Change("on");
        Assert.Equal(7, Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1].WindowDays);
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
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Filter = TaskFilter.OpenAndRecentlyClosed });
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        page.Find("#completion-window-days-custom").Change("on");
        int reads = Server.CallsTo<IProjectService>(service => service.GetProjectAsync(default!, default)).Count;

        page.Find("#completion-window-custom").Change(typed);
        page.Find("#completion-window-form").Submit();

        Assert.Contains("Use a whole number of days, at least 1.", page.Find("#completion-window-form").TextContent);
        Assert.Equal(reads, Server.CallsTo<IProjectService>(service => service.GetProjectAsync(default!, default)).Count);
        Assert.Equal("Set up the rig", page.Find("#task-name-21").TextContent.Trim());
    }

    [Fact]
    public void A_window_that_is_not_a_preset_shows_as_a_custom_one_with_its_days()
    {
        UseLanguage("en");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Filter = TaskFilter.OpenAndRecentlyClosed, WindowDays = 21 });

        IRenderedComponent<ProjectPage> page = OpenFilter(Show());

        Assert.True(page.Find("#completion-window-days-custom").HasAttribute("checked"));
        Assert.Equal("21", page.Find("#completion-window-custom").GetAttribute("value"));
    }

    [Fact]
    public void Closed_tasks_are_dimmed_in_the_list()
    {
        UseLanguage("en");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_WITH_CLOSED_TASKS);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["task-23", "task-24"], page.FindAll(".task-done").Select(row => row.Id));
    }

    [Fact]
    public void Grouping_under_Done_moves_the_closed_tasks_of_every_section_into_one_Done_group()
    {
        UseLanguage("en");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_WITH_CLOSED_TASKS);
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(["No section", "Polish"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));

        OpenFilter(page).Find("#group-done").Change(true);

        Assert.Equal(["No section", "Polish", "Done"], page.FindAll("#task-list h2.section-title").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["task-23", "task-24"], page.FindAll("#tasks-done li").Select(row => row.Id));
        Assert.Equal(["task-21"], page.FindAll("#tasks-none li").Select(row => row.Id));
        Assert.Equal(["task-22"], page.FindAll($"#tasks-{DefaultServerAnswers.SECTION} li").Select(row => row.Id));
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

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, (long?)DefaultServerAnswers.SECTION, "Grade the reel"), (sent.ProjectId, sent.SectionId, sent.Name));
        Assert.Equal(string.Empty, page.Find("#quick-add-31").GetAttribute("value"));
    }

    [Fact]
    public async Task A_quick_added_task_shows_and_its_box_is_empty_before_the_server_answers()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        TaskCompletionSource<long> held = Server.HoldNext<ITaskService, long>(service => service.QuickAddAsync(default!, default));

        page.Find("#quick-add-31").Change("Grade the reel");
        Task adding = page.Find("#quick-add-form-31").SubmitAsync();

        Assert.Contains("Grade the reel", page.Find(".is-being-added").TextContent);
        Assert.Equal(string.Empty, page.Find("#quick-add-31").GetAttribute("value"));
        await page.InvokeAsync(() => held.SetResult(77));
        await adding;
        page.WaitForAssertion(() => Assert.Empty(page.FindAll(".is-being-added")));
    }

    [Fact]
    public void A_refused_quick_add_takes_the_task_away_and_gives_its_name_back()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Server.Refuse<ITaskService, long>(service => service.QuickAddAsync(default!, default), Refusal.UnknownSection);

        page.Find("#quick-add-31").Change("Grade the reel");
        page.Find("#quick-add-form-31").Submit();

        Assert.Empty(page.FindAll(".is-being-added"));
        Assert.Equal("Grade the reel", page.Find("#quick-add-31").GetAttribute("value"));
        Assert.Contains("This section no longer exists.", page.Markup);
    }

    [Fact]
    public void Quick_add_in_the_group_with_no_section_sends_no_section()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#quick-add-none").Change("Grade the reel");
        page.Find("#quick-add-form-none").Submit();

        Assert.Null(Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default))).SectionId);
    }

    [Theory]
    [InlineData("en", "Enter the task's name, up to 500 characters.")]
    [InlineData("ar", "أدخل اسم المهمة في حدود 500 حرف.")]
    public void Quick_add_with_no_name_is_refused_before_anything_is_sent(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#quick-add-form-none").Submit();

        Assert.Empty(Server.CallsTo<ITaskService>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal(refusal, page.Find("#quick-add-none-refusal").TextContent);
    }

    [Fact]
    public void Adding_a_section_sends_its_name()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#section-name").Change("Later");
        page.Find("#add-section-form").Submit();

        NewSectionForm sent = Assert.Single(Server.Sent<IProjectService, NewSectionForm>(service => service.AddSectionAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, "Later"), (sent.ProjectId, sent.Name));
    }

    [Fact]
    public void Someone_who_may_not_change_the_project_sees_tasks_and_only_a_comment_form()
    {
        UseLanguage("en");
        Server.Answer<IProjectService, ProjectReviewRules>(service => service.GetReviewRulesAsync(0, default),
            new ProjectReviewRules(true, false, [], false));
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(null, false));
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false });
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEdit = false, CanAddToProject = false, Homes = [new TaskHomeView(DefaultServerAnswers.IDEAS, "أفكار", null, null, false)] });
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-name-21").Click();

        Assert.Equal(["comment-form", "comment-attach-link-form"], page.FindAll("form[id]").Select(form => form.Id));
        Assert.Empty(page.FindAll("#task-pane input:not([type=radio], [hidden]):not([id^=comment-attach])"));
        Assert.Contains("<strong>hero</strong>", page.Find("#task-pane .task-description").InnerHtml);
        Assert.Equal(["comment-body"], page.FindAll("#task-pane textarea").Select(box => box.Id));
    }

    [Fact]
    public void Clicking_a_tasks_name_opens_the_pane_without_selecting_the_name()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-name-21").Click();

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
        Assert.Equal(0, _elements.Selections);
    }

    [Fact]
    public void A_tasks_name_shares_its_line_with_empty_space_and_is_whole_on_hover()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains("task-name-line", page.Find("#task-name-21").ParentElement!.ClassList);
        Assert.DoesNotContain("flex-1", page.Find("#task-name-21").ClassList);
        Assert.Equal("Set up the rig", page.Find("#task-name-21").GetAttribute("title"));
    }

    [Theory]
    [InlineData("en", "Name", "Assignee", "Due date", "Status", "Tomorrow")]
    [InlineData("ar", "الاسم", "المُسنَد إليه", "تاريخ الاستحقاق", "الحالة", "غدًا")]
    public void The_list_heads_its_columns_and_names_the_person_or_else_the_team_of_each_task(string code, string name, string assignee, string due, string status, string date)
    {
        UseLanguage(code);
        TaskRow row = new(21, "Set up the rig", WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 9), AssigneeTeamName: "Rigging");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, [row, row with { Id = 22, Assignee = DefaultServerAnswers.SARA }, new TaskRow(23, "Nobody's", WorkStatus.ToDo, 0)])],
        });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal([name, assignee, due, status], page.FindAll(".task-table-head > *").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("Rigging", page.Find("#task-21 .task-cell-lead").TextContent.Trim());
        Assert.Contains(DefaultServerAnswers.SARA.Name, page.Find("#task-22 .task-cell-lead").TextContent);
        Assert.DoesNotContain("Rigging", page.Find("#task-22 .task-cell-lead").TextContent);
        Assert.Empty(page.Find("#task-23 .task-cell-lead").TextContent.Trim());
        Assert.Equal(date, page.Find("#task-21 .task-cell-due").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Add task")]
    [InlineData("ar", "إضافة مهمة")]
    public void Add_task_unfolds_the_first_section_and_puts_the_cursor_on_its_new_line(string code, string words)
    {
        UseLanguage(code);
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, []), DefaultServerAnswers.LAUNCH_DETAIL.Sections[1]], FoldedSectionIds = [DefaultServerAnswers.SECTION] });
        IRenderedComponent<ProjectPage> page = Show();
        Assert.True(page.Find("div:has(> #tasks-31)").HasAttribute("hidden"));
        Assert.Equal(words, page.Find("#add-task").TextContent.Trim());

        page.Find("#add-task").Click();

        Assert.False(page.Find("div:has(> #tasks-31)").HasAttribute("hidden"));
        Assert.Equal("quick-add-31", _elements.Focused[^1]);
    }

    [Fact]
    public void A_reader_is_offered_no_Add_task()
    {
        UseLanguage("en");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false });

        Assert.Empty(Show().FindAll("#add-task"));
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
    [InlineData("en", "Task", "Task name", "Description", "Assignee", "Subtasks")]
    [InlineData("ar", "المهمة", "اسم المهمة", "الوصف", "المُسنَد إليه", "المهام الفرعية")]
    public async Task The_pane_speaks_its_language(string code, string heading, string name, string description, string assignee, string subtasks)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Equal(heading, page.Find("#task-pane-heading").TextContent.Trim());
        Assert.Equal(name, page.Find("label[for=task-name]").TextContent);
        Assert.Equal(description, page.Find("#task-description-heading").TextContent);
        Assert.Equal(assignee, page.FindAll("#task-pane h3")[0].TextContent.Trim());
        Assert.Equal(subtasks, page.Find("#subtasks-section h3").TextContent.Trim());
        await page.EditDescriptionAsync();
        Assert.Equal(description, page.Find("#task-description-label").TextContent);
    }

    [Fact]
    public void A_task_off_the_review_path_is_completed_from_the_bar_and_its_status_is_not_picked_by_hand()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);
        Assert.Empty(page.FindAll("#task-status"));
        page.Find("#pane-complete").Click();

        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, WorkStatus.Done), (sent.TaskId, sent.Status));
    }

    [Fact]
    public async Task The_editor_is_a_text_box_holding_the_Markdown_and_every_format_is_offered()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);
        await page.EditDescriptionAsync();

        Assert.Equal("Rig the **hero**", page.Find("#task-description").GetAttribute("value"));
        Assert.Equal("TEXTAREA", page.Find("#task-description").TagName);
        Assert.Equal(
            ["Bold", "Italic", "Link", "Bulleted list", "Numbered list", "Heading 1", "Heading 2", "Heading 3", "Strikethrough", "Quote", "Code", "Code block", "Table", "Divider", "More formatting"],
            page.FindAll("#task-description-toolbar button").Select(button => button.GetAttribute("aria-label")));
        Assert.All(page.FindAll("#task-description-toolbar button"), button =>
        {
            Assert.Equal(button.GetAttribute("aria-label"), button.GetAttribute("title"));
            Assert.NotNull(button.QuerySelector("svg.icon"));
        });
    }

    [Fact]
    public async Task A_format_button_applies_its_format_and_the_text_the_browser_answers_is_what_saves()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        await page.EditDescriptionAsync();
        _textArea.Answer = "Rig the *hero*";

        page.Find("#task-description-toolbar [data-format=italic]").Click();

        Assert.Equal("Rig the *hero*", page.Find("#task-description").GetAttribute("value"));
        await page.LeaveTextAsync(_textArea, "task-description");
        Assert.Equal([EditorFormat.Italic], _textArea.Formats);
        Assert.Equal("Rig the *hero*", Assert.Single(Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default))).Description);
    }

    [Fact]
    public async Task A_format_the_browser_could_not_apply_leaves_the_text_alone()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        await page.EditDescriptionAsync();

        page.Find("#task-description-toolbar [data-format=bold]").Click();

        Assert.Equal("Rig the **hero**", page.Find("#task-description").GetAttribute("value"));
    }

    [Fact]
    public async Task Saving_the_name_leaves_the_description_being_typed_and_each_is_sent_by_itself()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        await page.EditDescriptionAsync();

        page.Find("#task-name").Change("Rig the hero");
        page.Find("#task-description").Input("New _words_ and <script>x</script>");
        page.Find("#task-name-form").Submit();
        await page.LeaveTextAsync(_textArea, "task-description");

        TaskRenameForm renamed = Assert.Single(Server.Sent<ITaskService, TaskRenameForm>(service => service.RenameTaskAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, "Rig the hero"), (renamed.TaskId, renamed.Name));
        TaskDescriptionForm described = Assert.Single(Server.Sent<ITaskService, TaskDescriptionForm>(service => service.DescribeTaskAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, "New _words_ and <script>x</script>"), (described.TaskId, described.Description));
    }

    [Theory]
    [InlineData("en", false)]
    [InlineData("ar", false)]
    [InlineData("en", true)]
    public async Task Another_task_opens_from_the_page_only_once_the_description_is_saved_or_given_up(string code, bool isBoard)
    {
        UseLanguage(code);
        Services.GetRequiredService<NavigationManager>().NavigateTo(isBoard ? ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH) : ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
        Server.Fault<ITaskService, SavedDescription>(service => service.DescribeTaskAsync(default!, default), new HttpRequestException());
        IRenderedComponent<ProjectPage> page = Show();
        OpenRow(21);
        await page.EditDescriptionAsync();
        page.Find("#task-description").Input("Rig the villain");

        OpenRow(DefaultServerAnswers.REVIEW_TASK);

        await page.WaitForAssertionAsync(() => Assert.Equal(["task-description-leave-dialog"], _elements.OpenedDialogs));
        await page.Find("#task-description-leave-stay").ClickAsync();
        Assert.Equal("Rig the villain", page.Find("#task-description").GetAttribute("value"));

        OpenRow(DefaultServerAnswers.REVIEW_TASK);
        await page.WaitForAssertionAsync(() => Assert.Equal(2, _elements.OpenedDialogs.Count));
        await page.Find("#task-description-leave").ClickAsync();

        await page.WaitForAssertionAsync(() => Assert.Empty(page.FindAll("#task-description")));
        Assert.Equal(DefaultServerAnswers.REVIEW_TASK, page.FindComponent<Components.TaskPane>().Instance.TaskId);

        void OpenRow(long taskId) => page.Find(isBoard ? $"#board-task-{taskId}" : $"#task-{taskId}").Click();
    }

    [Fact]
    public void Saving_with_no_name_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-name").Change(string.Empty);
        page.Find("#task-name-form").Submit();

        Assert.Empty(Server.CallsTo<ITaskService>(service => service.RenameTaskAsync(default!, default)));
        Assert.Equal("Enter the task's name, up to 500 characters.", page.Find("#task-name-refusal").TextContent);
    }

    [Fact]
    public void A_task_in_progress_is_marked_not_started_from_the_menu()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        page.Find("#task-actions-button").Click();
        Assert.Empty(page.FindAll("#start-task"));
        page.Find("#stop-task").Click();

        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, WorkStatus.ToDo), (sent.TaskId, sent.Status));
    }

    [Fact]
    public void A_refused_status_shows_what_it_was_refused_for()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        Server.Refuse<ITaskService>(service => service.SetStatusAsync(default!, default), Refusal.ProjectChangeNotAllowed);

        page.Find("#pane-complete").Click();

        Assert.Contains("Only the lead", page.Find("#task-pane [role=alert]").TextContent);
    }

    [Fact]
    public void The_pane_offers_the_assignable_people_and_choosing_one_assigns_them()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        Assert.Equal(["Unassigned", "Huda Karim", "Mona Al-Saud"], page.OptionsOf("task-assignee"));
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Assignee = new PersonSummary(7, "Huda Karim", "huda@alnoor.example") });
        page.Pick("task-assignee", 1);

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, 7L), (sent.TaskId, sent.PersonId));
        Assert.Equal(["Huda Karim", "Mona Al-Saud"], page.OptionsOf("task-assignee"));
    }

    [Fact]
    public void A_refused_assignment_shows_what_it_was_refused_for()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        Server.Refuse<ITaskService>(service => service.AssignTaskAsync(default!, default), Refusal.AssignmentNotAllowed);

        page.Pick("task-assignee", 1);

        Assert.Contains("lead-only", page.Find("#task-pane [role=alert]").TextContent);
    }

    [Theory]
    [InlineData("en", "Assignee", "Unassigned")]
    [InlineData("ar", "المُسنَد إليه", "غير مُسنَد")]
    public void Someone_who_may_not_assign_sees_the_assignee_without_a_picker(string code, string label, string nobody)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { CanAssign = false });
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Empty(page.FindAll("button#task-assignee"));
        Assert.Equal((label, nobody), (page.FindAll("#task-pane h3")[0].TextContent.Trim(), page.Find("p#task-assignee").TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Assignee")]
    [InlineData("ar", "المُسنَد إليه")]
    public void The_assignee_picker_speaks_its_language(string code, string label)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        Open(page, 21);

        Assert.Equal(label, page.Find("#task-assignee").GetAttribute("aria-label"));
    }

    [Fact]
    public async Task The_pane_lists_subtasks_in_order_and_a_drop_or_an_arrow_key_on_a_handle_sends_where_one_moved()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);

        Assert.Equal(["Skeleton", "Skin weights"], page.FindAll("#subtasks li .subtask-name").Select(name => name.TextContent.Trim()));
        Assert.Equal("Move \u2068Skeleton\u2069. Drag it, or press the up and down arrow keys.", page.Find("#subtask-handle-41").GetAttribute("aria-label"));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(41, null, 2)));
        page.Find("#subtask-handle-41").KeyDown(Key.Down);
        page.Find("#subtask-handle-42").KeyDown(Key.Up);
        page.Find("#subtask-handle-41").KeyDown(Key.Up);

        Assert.Equal([(41L, (long?)42L, true), (41L, 42L, true), (42L, 41L, false)],
            Server.Sent<ITaskService, MoveSubtaskForm>(service => service.MoveSubtaskAsync(default!, default))
                .Select(move => (move.SubtaskId, move.NeighbourId, move.IsAfterNeighbour)));
    }

    [Fact]
    public async Task A_row_of_the_list_is_dragged_by_its_handle_to_a_place_in_any_section()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(["", "31"], page.FindAll("#task-list [data-drop-list]").Select(list => list.GetAttribute("data-section-id") ?? string.Empty));
        Assert.Equal(2, page.FindAll("#task-list .task-item [data-drag-handle]").Count);

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(21, DefaultServerAnswers.SECTION, 2)));

        MoveTaskForm sent = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
        Assert.Equal((21L, (long?)DefaultServerAnswers.SECTION, (long?)22, true), (sent.TaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour));
    }

    [Fact]
    public void Arrow_keys_on_a_handle_move_a_task_into_the_next_section_and_stop_at_the_ends()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#task-handle-21").KeyDown(Key.Up);
        Assert.Empty(Server.CallsTo<ITaskHomeService>(service => service.MoveTaskAsync(default!, default)));
        page.Find("#task-handle-21").KeyDown(Key.Down);

        MoveTaskForm sent = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
        Assert.Equal((21L, (long?)DefaultServerAnswers.SECTION, (long?)22, false), (sent.TaskId, sent.SectionId, sent.NeighbourId, sent.IsAfterNeighbour));
    }

    [Theory]
    [InlineData("en", "Subtasks of \u2068Set up the rig\u2069")]
    [InlineData("ar", "المهام الفرعية لـ \u2068Set up the rig\u2069")]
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

        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((42L, WorkStatus.Done), (sent.TaskId, sent.Status));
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
        page.Find("#subtask-form-none").Submit();

        NewSubtaskForm sent = Assert.Single(Server.Sent<ITaskService, NewSubtaskForm>(service => service.AddSubtaskAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.SETUP_TASK, "Facial rig"), (sent.ParentId, sent.Name));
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
        Assert.Equal("Set up the rig", page.Find("#subtask-of bdi[dir=auto]").TextContent);
    }

    [Fact]
    public async Task A_subtask_pane_shows_its_parent_s_new_name_when_someone_else_renames_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        page.Find("#subtask-open-41").Click();
        Assert.Contains(new LiveItem(LiveItemKind.Task, 21), _feed.Watching);
        Server.Answer<ITaskService, long, TaskDetail>(service => service.GetTaskAsync(0, default), taskId => taskId switch
        {
            DefaultServerAnswers.SETUP_TASK => DefaultServerAnswers.SETUP_TASK_DETAIL with { Name = "Set up the new rig" },
            41 => DefaultServerAnswers.SKELETON_TASK_DETAIL,
            _ => throw new RefusedException(Refusal.UnknownTask),
        });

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
        Server.Answer<IProjectService, IReadOnlyList<ProjectMemberSummary>>(service => service.GetMembersAsync(0, default),
            [new ProjectMemberSummary(DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.SAAD.Name)]);

        IRenderedComponent<ProjectSettingsPage> page = ShowSettings();

        Assert.Equal(heading, page.Find("#project-members-section h2").TextContent.Trim());
        Assert.Equal([DefaultServerAnswers.SAAD.Name], page.FindAll("#project-members li bdi").Select(name => name.TextContent));
        Assert.Equal(add, page.Find("#add-project-member-form button[type=submit]").TextContent);
        IReadOnlyList<string> offered = page.OptionsOf("new-project-member");
        Assert.Equal(2, offered.Count);
        Assert.DoesNotContain(offered, name => name.Contains(DefaultServerAnswers.SAAD.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void A_public_project_has_no_member_list() => Assert.Empty(ShowSettings().FindAll("#project-members-section"));

    [Fact]
    public void An_editor_adds_and_removes_members()
    {
        UseLanguage("en");
        MakeLaunchPrivate();
        Server.Answer<IProjectService, IReadOnlyList<ProjectMemberSummary>>(service => service.GetMembersAsync(0, default),
            [new ProjectMemberSummary(DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.SAAD.Name)]);
        IRenderedComponent<ProjectSettingsPage> page = ShowSettings();

        page.Pick("new-project-member", 0);
        page.Find("#add-project-member-form").Submit();
        page.Find($"#remove-project-member-{DefaultServerAnswers.SAAD.Id}").Click();

        ProjectMemberForm added = Assert.Single(Server.Sent<IProjectService, ProjectMemberForm>(service => service.AddMemberAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, DefaultServerAnswers.HUDA.Id), (added.ProjectId, added.PersonId));
        ProjectMemberForm removed = Assert.Single(Server.Sent<IProjectService, ProjectMemberForm>(service => service.RemoveMemberAsync(default!, default)));
        Assert.Equal(DefaultServerAnswers.SAAD.Id, removed.PersonId);
        Assert.Equal("Remove \u2068Saad Al-Qahtani\u2069", page.Find($"#remove-project-member-{DefaultServerAnswers.SAAD.Id}").GetAttribute("aria-label"));
    }

    [Fact]
    public void Someone_who_cannot_edit_sees_the_members_without_controls()
    {
        UseLanguage("en");
        MakeLaunchPrivate(canEdit: false);
        Server.Answer<IProjectService, IReadOnlyList<ProjectMemberSummary>>(service => service.GetMembersAsync(0, default),
            [new ProjectMemberSummary(DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.SAAD.Name)]);

        IRenderedComponent<ProjectSettingsPage> page = ShowSettings();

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
        Server.Answer<IProjectService, IReadOnlyList<ProjectMemberSummary>>(service => service.GetMembersAsync(0, default),
            [new ProjectMemberSummary(DefaultServerAnswers.SAAD.Id, DefaultServerAnswers.SAAD.Name)]);

        AssertFitsAPhone(ShowSettings());
    }

    [Fact]
    public async Task A_task_added_by_someone_else_appears_in_the_list_without_reloading()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal([new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH), new LiveItem(LiveItemKind.ProjectFields, DefaultServerAnswers.LAUNCH),
            new LiveItem(LiveItemKind.ProjectTags, DefaultServerAnswers.LAUNCH)], _feed.Watching);
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, [.. DefaultServerAnswers.LAUNCH_DETAIL.Sections[0].Tasks, new TaskRow(23, "Grade the reel", WorkStatus.ToDo, 0)]), DefaultServerAnswers.LAUNCH_DETAIL.Sections[1]],
        });

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.Equal("Grade the reel", page.Find("#task-name-23").TextContent.Trim());
    }

    [Fact]
    public async Task A_subtask_added_by_someone_else_appears_in_the_open_pane_and_the_pane_is_watched_only_while_open()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, 21);
        Assert.Contains(new LiveItem(LiveItemKind.Task, 21), _feed.Watching);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { SubtaskSections = [new SectionView(null, null, [.. DefaultServerAnswers.SETUP_TASK_DETAIL.Subtasks, new TaskRow(43, "Weight the paint", WorkStatus.ToDo, 0)])] });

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
        await page.EditDescriptionAsync();
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Name = "Set up the new rig", Description = "Rig it", DescriptionVersion = 1 });

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, 21)));

        Assert.Equal(("Set up the new rig", "Rig it"), (page.Find("#task-name").GetAttribute("value"), page.Find("#task-description").GetAttribute("value")));
        page.Find("#task-name").Change("My own name");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Name = "Theirs again", Description = "Rig it", DescriptionVersion = 1 });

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
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [new TaskRow(21, "Set up the rig", WorkStatus.ToDo, 0, IsToReassign: true)])] });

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
        Server.Refuse<IProjectService>(service => service.GetProjectAsync(default!, default), Refusal.UnknownProject);

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.Equal(notFound, page.Find("h1").TextContent.Trim());
        Assert.Empty(page.FindAll("#task-list, #owned-by"));
        Assert.Equal([LiveItem.ProjectList], _feed.Watching);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This project does not exist.")]
    [InlineData("ar", "هذا المشروع غير موجود.")]
    public async Task Regaining_access_to_a_missing_project_shows_it_again_without_reloading(string code, string notFound)
    {
        UseLanguage(code);
        Server.Refuse<IProjectService>(service => service.GetProjectAsync(default!, default), Refusal.UnknownProject);
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(notFound, page.Find("h1").TextContent.Trim());
        Assert.Equal([LiveItem.ProjectList], _feed.Watching);
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL);

        await page.InvokeAsync(() => _feed.RaiseAsync(LiveItem.ProjectList));

        Assert.Equal("Launch", page.Find("h1 bdi[dir=auto]").TextContent);
        Assert.NotEmpty(page.FindAll("#task-list"));
        Assert.Equal([new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH), new LiveItem(LiveItemKind.ProjectFields, DefaultServerAnswers.LAUNCH),
            new LiveItem(LiveItemKind.ProjectTags, DefaultServerAnswers.LAUNCH)], _feed.Watching);
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task A_slow_earlier_project_answer_does_not_replace_a_newer_one()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = OpenFilter(Show());
        TaskCompletionSource<ProjectDetail> slowFirst = Server.HoldNext<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default));
        page.Find("#task-filter-All").Change("on");
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, [new TaskRow(99, "Newer task", WorkStatus.ToDo, 0)])],
        });

        page.Find("#task-filter-Incomplete").Change("on");
        Assert.Equal("Newer task", page.Find("#task-name-99").TextContent.Trim());

        slowFirst.SetResult(DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, [new TaskRow(88, "Stale task", WorkStatus.ToDo, 0)])],
        });
        await page.InvokeAsync(Task.Yield);

        Assert.NotEmpty(page.FindAll("#task-name-99"));
        Assert.Empty(page.FindAll("#task-name-88"));
    }

    [Fact]
    public async Task A_slow_earlier_project_switch_does_not_replace_a_newer_project()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        TaskCompletionSource<ProjectDetail> slowOther = Server.HoldNext<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default));
        Task firstSwitch = page.InvokeAsync(() => page.Render(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH + 1)));
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Name = "Back to Launch" });

        page.Render(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
        Assert.Equal("Back to Launch", page.Find("h1 bdi[dir=auto]").TextContent);

        slowOther.SetResult(DefaultServerAnswers.LAUNCH_DETAIL with { Id = DefaultServerAnswers.LAUNCH + 1, Name = "Stale project" });
        await firstSwitch;

        Assert.Equal("Back to Launch", page.Find("h1 bdi[dir=auto]").TextContent);
    }

    [Fact]
    public void Assigning_a_task_from_the_pane_reloads_the_project_once()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, DefaultServerAnswers.SETUP_TASK);
        Server.ClearCalls();

        page.Pick("task-assignee", 1);

        Assert.Single(Server.CallsTo<IProjectService>(service => service.GetProjectAsync(default!, default)));
    }

    [Fact]
    public void Assigning_a_task_out_of_sight_closes_its_pane_and_reloads_the_project_once()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Open(page, DefaultServerAnswers.SETUP_TASK);
        Server.ClearCalls();
        Server.Refuse<ITaskService>(service => service.GetTaskAsync(0, default), Refusal.UnknownTask);

        page.Pick("task-assignee", 1);

        Assert.Empty(page.FindAll("#task-pane"));
        Assert.Single(Server.CallsTo<IProjectService>(service => service.GetProjectAsync(default!, default)));
    }

    private void AnswerLaunch(ProjectDetail launch) =>
        DefaultServerAnswers.AnswerProject(Server, launch);

    private void ShowSetupAs(WorkStatus status) =>
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, [new TaskRow(DefaultServerAnswers.SETUP_TASK, "Set up the rig", status, 0)])],
        });

    private void MakeLaunchPrivate(bool canEdit = true)
    {
        AnswerLaunch(DefaultServerAnswers.LAUNCH_DETAIL with { Visibility = ItemVisibility.Private, CanEdit = canEdit });
        Server.Answer<IProjectService, ProjectSettings>(service => service.GetProjectSettingsAsync(0, default),
            DefaultServerAnswers.LAUNCH_SETTINGS with { Visibility = ItemVisibility.Private, CanEdit = canEdit });
    }

    private static void Open(IRenderedComponent<ProjectPage> page, long taskId) => page.Find($"#task-{taskId}").Click();

    private static IRenderedComponent<ProjectPage> OpenFilter(IRenderedComponent<ProjectPage> page)
    {
        page.Find("#show-tasks-button").Click();
        return page;
    }

    private IRenderedComponent<ProjectPage> Show() =>
        Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<ProjectSettingsPage> ShowSettings() =>
        Render<ProjectSettingsPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
}
