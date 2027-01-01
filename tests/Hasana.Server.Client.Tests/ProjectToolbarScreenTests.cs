using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The toolbar of a project's tabs, the line under it, the headings that sort and the sections a filter finds nothing in.</summary>
public sealed class ProjectToolbarScreenTests : ProjectPageContextBase
{
    private const long DESIGN = 31;
    private const long AFTERCARE = 32;
    private const long BUILD = 33;
    private const long POINTS = 6;

    private static readonly string LATE = FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))!;

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubChangeFeed _feed = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private StubBrowserElements Elements => (StubBrowserElements)Services.GetRequiredService<IBrowserElements>();

    public ProjectToolbarScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IChangeFeed>(_feed);
        Server.Answer<ITaskHomeService>(service => service.MoveTaskAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "2 of 30 tasks", "Incomplete tasks · 6 completed hidden", "Clear all")]
    [InlineData("ar", "2 من 30 مهمة", "المهام غير المكتملة · 6 مهام مكتملة مخفية", "مسح الكل")]
    public void The_line_says_how_many_tasks_show_and_are_hidden_and_shows_those_with_one_press(string code, string count, string completion, string clear)
    {
        UseLanguage(code);
        Serve(Holding(TaskFilter.Incomplete, 2));
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH).WithFilter(LATE)}&show=Incomplete");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(TaskFilter.Incomplete, ProjectLoads()[^1].Filter);

        Assert.Equal((count, "status"), (Text(page, "#shown-count"), page.Find("#shown-count").GetAttribute("role")));
        Assert.Equal(completion, Text(page, "#shown-completion"));
        Assert.Equal(clear, Text(page, "#filter-clear"));
        AssertFitsAPhone(page);

        page.Find("#show-hidden-tasks").Click();

        Assert.Null(ProjectLoads()[^1].Filter);
        Assert.Equal("display-button", Elements.Focused[^1]);
    }

    [Theory]
    [InlineData(TaskFilter.All, null, "3 tasks", "All tasks")]
    [InlineData(TaskFilter.All, 7, "3 of 36 tasks", "All tasks")]
    [InlineData(TaskFilter.Incomplete, null, "3 tasks", "Incomplete tasks · 6 completed hidden")]
    [InlineData(TaskFilter.OpenAndRecentlyClosed, null, "3 tasks", "Incomplete and recently completed, last 14 days · 6 more hidden")]
    [InlineData(TaskFilter.OpenAndRecentlyClosed, 7, "3 tasks", "Incomplete and recently completed, last 14 days · other tasks hidden")]
    [InlineData(TaskFilter.OpenAndRecentlyClosed, 14, "3 of 34 tasks", "Incomplete and recently completed, last 14 days · 2 more hidden")]
    public void The_line_gives_only_the_numbers_the_page_knows(TaskFilter shown, int? windowDays, string count, string completion)
    {
        UseLanguage("en");
        Serve(Holding(shown, 3) with { Totals = new TaskTotals(36, 30, 4, windowDays) });
        if (windowDays is not null)
            Filter(LATE);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal((count, completion), (Text(page, "#shown-count"), Text(page, "#shown-completion")));
    }

    [Fact]
    public void The_line_counts_the_completed_tasks_too_when_the_filter_asks_for_them()
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.Incomplete, 3) with { IsCompletedAsked = true });
        Filter(LATE);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(("3 of 36 tasks", "Completed tasks shown because of the filter"), (Text(page, "#shown-count"), Text(page, "#shown-completion")));
    }

    [Theory]
    [InlineData("calendar")]
    [InlineData("timeline")]
    public void The_Calendar_and_the_Timeline_have_the_line_and_Display_with_the_completed_tasks_alone(string view)
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.Incomplete, 2) with { Totals = null });
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?view={view}");
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(("2 tasks", "Incomplete tasks · completed tasks hidden"), (Text(page, "#shown-count"), Text(page, "#shown-completion")));
        page.Find("#display-button").Click();
        Assert.Single(page.FindAll("#task-filter"));
        Assert.Empty(page.FindAll("#display-menu [id^=task-sort-], #display-menu [id^=group-by-], #show-tags"));
    }

    [Fact]
    public async Task The_numbers_follow_a_live_change_and_a_task_completed_here()
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.Incomplete, 2));
        Filter(LATE);
        IRenderedComponent<ProjectPage> page = Show();

        await page.Find("#task-11 .check-circle").ClickAsync();
        Assert.Equal("2 of 30 tasks", Text(page, "#shown-count"));

        Serve(Holding(TaskFilter.Incomplete, 1) with { Totals = new TaskTotals(36, 29, 7, null) });
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Equal(("1 of 29 tasks", "Incomplete tasks · 7 completed hidden"), (Text(page, "#shown-count"), Text(page, "#shown-completion"))));
        Assert.Single(page.FindAll("[data-opens-task]"));
    }

    [Fact]
    public void Clear_all_takes_off_quick_filters_that_are_on_alone()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Empty(page.FindAll("#filter-clear"));

        page.Find("#quick-Mine").Click();
        Assert.Equal("true", page.Find("#quick-Mine").GetAttribute("aria-pressed"));
        Assert.Empty(page.FindAll(".filter-chip"));
        page.Find("#filter-clear").Click();

        Assert.Equal("false", page.Find("#quick-Mine").GetAttribute("aria-pressed"));
        Assert.DoesNotContain("filter=", Navigation.Uri);
        Assert.Empty(page.FindAll("#filter-clear"));
    }

    [Theory]
    [InlineData("en", "Due date ascending", "Due date descending", "Sorted by \u2068Due date\u2069, ascending", "In section order")]
    [InlineData("ar", "تاريخ الاستحقاق تصاعديًا", "تاريخ الاستحقاق تنازليًا", "مرتّب حسب \u2068تاريخ الاستحقاق\u2069، تصاعديًا", "بترتيب القسم")]
    public void A_heading_sorts_then_reverses_then_goes_back_and_says_so(string code, string rising, string falling, string told, string back)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#sort-by-DueDate").Click();
        Assert.Equal((rising, "true"), (Words(page, "#sort-by-DueDate"), page.Find("#sort-by-DueDate").GetAttribute("aria-pressed")));
        Assert.Equal((told, "status"), (Text(page, "#shown-order"), page.Find("#shown-order").GetAttribute("role")));
        Assert.Contains("sort=DueDate", Navigation.Uri);

        page.Find("#sort-by-DueDate").Click();
        Assert.Equal(falling, Words(page, "#sort-by-DueDate"));
        Assert.Contains("sort=-DueDate", Navigation.Uri);
        Assert.True(ProjectLoads()[^1].IsSortDescending);

        page.Find("#sort-by-DueDate").Click();
        Assert.Equal((back, "false"), (Text(page, "#shown-order"), page.Find("#sort-by-DueDate").GetAttribute("aria-pressed")));
        Assert.Equal(TaskSort.Position, ProjectLoads()[^1].Sort);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void The_heading_of_a_Custom_field_sorts_by_it_and_the_address_keeps_it()
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.All, 2));
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?fields=tags.{POINTS}");
        IRenderedComponent<ProjectPage> page = Show();

        page.Find($"#sort-by-{POINTS}").Click();

        Assert.Contains($"sort={POINTS}", Navigation.Uri);
        Assert.Equal((TaskSort.Field, POINTS), (ProjectLoads()[^1].Sort, ProjectLoads()[^1].SortFieldId));
        Assert.Contains($"sort={POINTS}", page.Find("#view-board").GetAttribute("href"));
        Assert.Equal("Points ascending", Words(page, $"#sort-by-{POINTS}"));
    }

    [Fact]
    public void A_sort_by_a_field_the_project_no_longer_lists_shows_as_the_section_order()
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.All, 2));
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?sort=99");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("Display", page.Find("#display-button").GetAttribute("aria-label"));
        page.Find("#display-button").Click();
        Assert.Equal("true", page.Find("#task-sort-Position").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void A_default_that_sorts_by_a_field_the_project_no_longer_lists_shows_as_the_section_order()
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.All, 2));
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
            new PageDefault(new SavedViewSummary(1, "Default", true, new SavedViewSettings { Ordering = TaskOrdering.ByField(99) }), true));

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() => Assert.Contains("sort=99", Navigation.Uri));
        Assert.Equal("Display", page.Find("#display-button").GetAttribute("aria-label"));
        Assert.Equal("In section order", Text(page, "#shown-order"));
        page.Find("#display-button").Click();
        Assert.Equal("true", page.Find("#task-sort-Position").GetAttribute("aria-pressed"));
    }

    [Fact]
    public void Display_stays_open_reverses_the_picked_sort_and_holds_the_grouping_the_fields_and_the_completed_tasks()
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.CompletedOnly, 2));
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#display-button").Click();

        page.Find($"#task-sort-field-{POINTS}").Click();
        page.Find($"#task-sort-field-{POINTS}").Click();

        Assert.Equal((TaskSort.Field, true), (ProjectLoads()[^1].Sort, ProjectLoads()[^1].IsSortDescending));
        Assert.Equal("Points descending", Words(page, $"#task-sort-field-{POINTS}"));
        Assert.Single(page.FindAll("#group-by-Status"));
        Assert.Single(page.FindAll($"#show-field-{POINTS}"));
        Assert.Single(page.FindAll("#completion-window"));
        Assert.Single(page.FindAll("#group-done"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No match in Aftercare, Build", "Show", "Hide")]
    [InlineData("ar", "لا تطابق في Aftercare، Build", "عرض", "إخفاء")]
    public void Sections_without_a_match_fold_into_one_line_until_asked_for_or_the_filter_is_cleared(string code, string line, string show, string hide)
    {
        UseLanguage(code);
        Serve(Holding(TaskFilter.All, 2));
        Filter(LATE);
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal([DESIGN], HeadedSections(page));
        Assert.Equal(line, Plain(Text(page, "#sections-without-match p")).Replace(" و", "، ", StringComparison.Ordinal).Replace(" and ", ", ", StringComparison.Ordinal));
        Assert.Equal(show, Text(page, "#show-sections-without-match"));
        AssertFitsAPhone(page);
        page.Find("#show-sections-without-match").Click();
        Assert.Equal([DESIGN, AFTERCARE, BUILD], HeadedSections(page));
        Assert.Equal(hide, Text(page, "#show-sections-without-match"));
        page.Find("#show-sections-without-match").Click();
        Assert.Equal([DESIGN], HeadedSections(page));

        page.Find("#filter-clear").Click();

        Assert.Equal([DESIGN, AFTERCARE, BUILD], HeadedSections(page));
        Assert.Empty(page.FindAll("#sections-without-match"));
    }

    [Fact]
    public async Task A_section_whose_last_match_goes_stays_open_with_what_is_typed_in_it()
    {
        IRenderedComponent<ProjectPage> page = await ShowWithLastMatchGoneAsync();
        Assert.Equal([DESIGN], HeadedSections(page));
    }

    [Fact]
    public async Task A_section_kept_open_folds_once_other_completed_tasks_are_asked_for()
    {
        IRenderedComponent<ProjectPage> page = await ShowWithLastMatchGoneAsync();
        Assert.Equal([DESIGN], HeadedSections(page));

        Serve(Holding(TaskFilter.Incomplete, 0));
        page.Find("#display-button").Click();
        page.Find("#task-filter-Incomplete").Change(true);

        page.WaitForAssertion(() => Assert.Empty(HeadedSections(page)));
    }

    [Fact]
    public void Arrow_keys_move_a_section_past_those_folded_away()
    {
        UseLanguage("en");
        ProjectDetail held = Holding(TaskFilter.All, 2);
        Serve(held with { Sections = [held.Sections[0], held.Sections[1], held.Sections[2], held.Sections[3] with { Tasks = [new TaskRow(21, "Task 21", WorkStatus.ToDo, 0)] }] });
        Filter(LATE);
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal([DESIGN, BUILD], HeadedSections(page));

        page.Find($"#section-handle-{DESIGN}").KeyDown("ArrowUp");
        page.Find($"#section-handle-{DESIGN}").KeyDown("ArrowDown");

        MoveSectionForm move = Assert.Single(Server.Sent<IProjectService, MoveSectionForm>(service => service.MoveSectionAsync(default!, default)));
        Assert.Equal((DESIGN, 2), (move.SectionId, move.Places));
    }

    [Theory]
    [InlineData("en", "Aftercare, no match. Show the section")]
    [InlineData("ar", "Aftercare، لا تطابق. عرض القسم")]
    public async Task A_Board_column_without_a_match_is_a_strip_that_opens_and_takes_a_task(string code, string name)
    {
        UseLanguage(code);
        Serve(Holding(TaskFilter.All, 2));
        Navigation.NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH).WithFilter(LATE));
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(2, page.FindAll(".board-column.is-away").Count);
        Assert.Equal(name, Plain(page.Find($"#board-open-{AFTERCARE}").GetAttribute("aria-label")!));
        Assert.Single(page.FindAll($".is-away [data-drop-list][data-section-id='{AFTERCARE}']"));
        AssertFitsAPhone(page);

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, AFTERCARE, 1)));
        MoveTaskForm move = Assert.Single(Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default)));
        Assert.Equal((11, AFTERCARE), (move.TaskId, move.SectionId));

        await page.Find($"#board-open-{BUILD}").ClickAsync();
        Assert.Empty(page.FindAll($"#board-open-{BUILD}"));
        Assert.Equal(QuickAdd.InputIdOf(BUILD), Elements.Focused[^1]);
    }

    /// <summary>The List filtered to what Design alone matches, once its matches have gone.</summary>
    private async Task<IRenderedComponent<ProjectPage>> ShowWithLastMatchGoneAsync()
    {
        UseLanguage("en");
        Serve(Holding(TaskFilter.All, 2));
        Filter(LATE);
        IRenderedComponent<ProjectPage> page = Show();

        Serve(Holding(TaskFilter.All, 0));
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("[data-opens-task]")));
        return page;
    }

    private static string Text(IRenderedComponent<ProjectPage> page, string selector) => page.Find(selector).TextContent.Trim();

    /// <summary>The words of an element, one space between its parts.</summary>
    private static string Words(IRenderedComponent<ProjectPage> page, string selector) => string.Join(' ', page.Find(selector).TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary><paramref name="text" /> without the isolates around typed names.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private static List<long> HeadedSections(IRenderedComponent<ProjectPage> page) =>
        new[] { DESIGN, AFTERCARE, BUILD }.Where(id => page.FindAll($"#section-handle-{id}").Count > 0).ToList();

    /// <summary>A project of 30 open and 6 completed tasks that shows <paramref name="count" /> in Design, and none in Aftercare and Build.</summary>
    private static ProjectDetail Holding(TaskFilter filter, int count) => DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Filter = filter,
        Sections =
        [
            new SectionView(null, null, []),
            new SectionView(DESIGN, "Design", Enumerable.Range(11, count).Select(id => new TaskRow(id, $"Task {id}", WorkStatus.ToDo, 0)).ToList()),
            new SectionView(AFTERCARE, "Aftercare", []),
            new SectionView(BUILD, "Build", []),
        ],
        Fields = [new FieldColumn(POINTS, "Points", CustomFieldKind.Number)],
        Totals = new TaskTotals(36, 30, 6, null),
    };

    private void Serve(ProjectDetail detail) => Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), detail);

    private void Filter(string filter) => Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH).WithFilter(filter));
}
