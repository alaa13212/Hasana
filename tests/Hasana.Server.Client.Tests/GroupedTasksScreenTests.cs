using System.Globalization;
using Bunit;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.Setup;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>How a project's List and Board group their tasks inside each section, on Tuesday 8 December 2026.</summary>
public sealed class GroupedTasksScreenTests : ProjectPageContextBase
{
    private const long POLISH = 31;
    private const long PLATFORM = 5;
    private const long POINTS = 6;
    private const long SHIP_BY = 7;
    private const long EFFORT = 8;

    private static readonly PersonSummary HUDA = new(1, "Huda Zaid", "huda@alnoor.example");
    private static readonly TaskGrouping BY_ASSIGNEE = new(TaskGroupBy.Assignee);
    private static readonly GroupField PLATFORMS = new(PLATFORM, "Platform", CustomFieldKind.Dropdown, [new CustomFieldOptionSummary(52, "Windows"), new CustomFieldOptionSummary(51, "Android")]);

    private readonly StubBrowserDragging _dragging = new();
    private readonly WorkingCalendar _calendar = new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider(DefaultServerAnswers.POSTED));

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public GroupedTasksScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Server.Answer<ISelectionService>(service => service.MoveAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "No assignee")]
    [InlineData("ar", "غير مُسنَدة")]
    public void People_stand_by_name_inside_each_section_and_the_tasks_of_nobody_last(string code, string nobody)
    {
        UseLanguage(code);
        ProjectDetail detail = Holding([Row(11), Row(12, MONA), Row(13, HUDA), Row(14, MONA)], [Row(21, MONA)]);

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, BY_ASSIGNEE))
        {
            Assert.Equal(["Huda Zaid 1", "Mona Al-Saud 2", $"{nobody} 1", "Mona Al-Saud 1"], Titles(view));
            Assert.Equal([13L, 12, 14, 11, 21], Shown(view));
            AssertFitsAPhone(view);
        }
    }

    [Theory]
    [InlineData("en", "To do", "In progress", "Done")]
    [InlineData("ar", "للتنفيذ", "قيد التنفيذ", "تم")]
    public void Statuses_keep_their_own_order_and_one_without_a_task_is_not_shown(string code, string toDo, string inProgress, string done)
    {
        UseLanguage(code);
        ProjectDetail detail = Holding([InStatus(11, WorkStatus.Done), InStatus(12, WorkStatus.InProgress), InStatus(13, WorkStatus.ToDo)], []);

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, new TaskGrouping(TaskGroupBy.Status)))
        {
            Assert.Equal([$"{toDo} 1", $"{inProgress} 1", $"{done} 1"], Titles(view));
            Assert.Equal([13L, 12, 11], Shown(view));
        }
    }

    [Theory]
    [InlineData("en", "No value")]
    [InlineData("ar", "بلا قيمة")]
    public void The_options_of_a_Dropdown_field_keep_their_own_order(string code, string none)
    {
        UseLanguage(code);
        ProjectDetail detail = Holding([Row(11), OnPlatform(12, 51), OnPlatform(13, 52)], []) with { GroupField = PLATFORMS };

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, TaskGrouping.ByField(PLATFORM)))
            Assert.Equal(["Windows 1", "Android 1", $"{none} 1"], Titles(view));
    }

    [Theory]
    [InlineData("en", "November 2025", "November 2026", "December 2026", "Today", "This week", "Next week", "Later", "No due date")]
    [InlineData("ar", "نوفمبر 2025", "نوفمبر 2026", "ديسمبر 2026", "اليوم", "هذا الأسبوع", "الأسبوع التالي", "لاحقًا", "بدون تاريخ استحقاق")]
    public void Due_dates_before_today_group_by_month_and_the_others_by_how_near_they_are(string code, params string[] titles)
    {
        UseLanguage(code);
        ProjectDetail detail = Holding(
        [
            Row(11), Due(12, new DateOnly(2027, 3, 1)), Due(13, new DateOnly(2026, 12, 19)), Due(14, new DateOnly(2026, 12, 13)), Due(15, new DateOnly(2026, 12, 12)),
            Due(16, new DateOnly(2026, 12, 8)), Due(17, new DateOnly(2026, 12, 7)), Due(18, new DateOnly(2026, 11, 30)), Due(19, new DateOnly(2026, 11, 1)), Due(20, new DateOnly(2025, 11, 1)),
        ], []);

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, new TaskGrouping(TaskGroupBy.DueDate)))
        {
            Assert.Equal(titles.Zip([1, 2, 1, 1, 1, 2, 1, 1], (title, count) => $"{title} {count}"), Titles(view));
            Assert.Equal([20L, 18, 19, 17, 16, 15, 13, 14, 12, 11], Shown(view));
            AssertFitsAPhone(view);
        }
    }

    [Theory]
    [InlineData("en", "November 2026", "Today", "Later", "No value")]
    [InlineData("ar", "نوفمبر 2026", "اليوم", "لاحقًا", "بلا قيمة")]
    public void The_days_of_a_Date_field_group_as_due_dates_do(string code, params string[] titles)
    {
        UseLanguage(code);
        ProjectDetail detail = Holding([Row(11), OnDay(12, new DateOnly(2027, 3, 1)), OnDay(13, new DateOnly(2026, 12, 8)), OnDay(14, new DateOnly(2026, 11, 30))], [])
            with
        { GroupField = new GroupField(SHIP_BY, "Ship by", CustomFieldKind.Date, []) };

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, TaskGrouping.ByField(SHIP_BY)))
        {
            Assert.Equal(titles.Select(title => $"{title} 1"), Titles(view));
            Assert.Equal([14L, 13, 12, 11], Shown(view));
        }
    }

    [Theory]
    [InlineData("en", "Up to 1 hour", "Up to 4 hours", "Up to 8 hours", "Up to 40 hours", "Longer than 40 hours", "No value")]
    [InlineData("ar", "حتى ساعة واحدة", "حتى 4 ساعات", "حتى 8 ساعات", "حتى 40 ساعة", "أطول من 40 ساعة", "بلا قيمة")]
    public void The_lengths_of_a_Duration_field_group_by_fixed_ranges_each_with_its_last_hour(string code, params string[] titles)
    {
        UseLanguage(code);
        ProjectDetail detail = Holding(
        [
            Row(11), Lasting(12, 144060), Lasting(13, 144000), Lasting(14, 28860), Lasting(15, 28800), Lasting(16, 14400), Lasting(17, 3660), Lasting(18, 3600), Lasting(19, 0),
        ], []) with
        { GroupField = new GroupField(EFFORT, "Effort", CustomFieldKind.Duration, []) };

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, TaskGrouping.ByField(EFFORT)))
        {
            Assert.Equal(titles.Zip([2, 2, 1, 2, 1, 1], (title, count) => $"{title} {count}"), Titles(view));
            Assert.Equal([18L, 19, 16, 17, 15, 13, 14, 12, 11], Shown(view));
            AssertFitsAPhone(view);
        }
    }

    [Fact]
    public void A_range_no_task_falls_in_is_not_shown()
    {
        UseLanguage("en");
        ProjectDetail detail = Holding([Lasting(11, 144060), Lasting(12, 60)], []) with { GroupField = new GroupField(EFFORT, "Effort", CustomFieldKind.Duration, []) };

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, TaskGrouping.ByField(EFFORT)))
            Assert.Equal(["Up to 1 hour 1", "Longer than 40 hours 1"], Titles(view));
    }

    [Theory]
    [InlineData("en", "November 2026", "Today", "Not completed")]
    [InlineData("ar", "نوفمبر 2026", "اليوم", "غير مكتملة")]
    public void Completion_dates_go_by_the_organisation_s_day_and_the_Done_group_parts_too(string code, string november, string today, string open)
    {
        UseLanguage(code);
        ProjectDetail detail = Holding([Row(11), Closed(12, new DateTimeOffset(2026, 12, 7, 21, 30, 0, TimeSpan.Zero)), Closed(13, new DateTimeOffset(2026, 11, 3, 9, 0, 0, TimeSpan.Zero))], []);

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(detail, new TaskGrouping(TaskGroupBy.CompletedOn)))
        {
            Assert.Equal([$"{november} 1", $"{today} 1", $"{open} 1"], Titles(view));

            view.Render(parameters => parameters.Add(shown => shown.IsDoneGrouped, true));

            Assert.Equal([$"{open} 1", $"{november} 1", $"{today} 1"], Titles(view));
            Assert.Equal([11L, 13, 12], Shown(view));
        }
    }

    [Theory]
    [InlineData("en", "To move a task to another group, change its value in the task.")]
    [InlineData("ar", "لنقل مهمة إلى مجموعة أخرى، غيّر قيمتها في المهمة نفسها.")]
    public async Task A_drop_into_another_group_changes_nothing_and_says_why(string code, string words)
    {
        UseLanguage(code);
        List<string> said = [];
        Services.GetRequiredService<IShortcuts>().Said += Keep;

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(Holding([Row(11, HUDA), Row(12, MONA)], [Row(21, MONA)]), BY_ASSIGNEE))
        {
            said.Clear();

            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, null, 1, Group: "8")));
            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, POLISH, 1, Group: "8")));
            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, null, 1)));

            Assert.Equal([words, words, words], said);
            Assert.Empty(Moves());
            Assert.Equal([11L, 12, 21], Shown(view));
        }

        void Keep(object? sender, string text) => said.Add(text);
    }

    [Theory]
    [InlineData("en", "Tasks stand by the day they were completed, so they can't move to another group.")]
    [InlineData("ar", "تُجمَّع المهام هنا حسب يوم إكمالها، فلا يمكن نقلها إلى مجموعة أخرى.")]
    public async Task A_drop_into_another_day_of_completion_says_that_it_stands(string code, string words)
    {
        UseLanguage(code);
        List<string> said = [];
        Services.GetRequiredService<IShortcuts>().Said += Keep;

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(Holding([Row(11), Closed(12, DefaultServerAnswers.POSTED)], []), new TaskGrouping(TaskGroupBy.CompletedOn)))
        {
            said.Clear();

            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, null, 1, Group: nameof(TaskGroupSpan.Today))));

            Assert.Equal([words], said);
            Assert.Empty(Moves());
        }

        void Keep(object? sender, string text) => said.Add(text);
    }

    [Fact]
    public async Task A_drop_within_the_group_of_any_section_goes_beside_the_task_of_that_group_it_lands_at()
    {
        UseLanguage("en");

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(Holding([Row(11, HUDA), Row(12, MONA), Row(13, HUDA)], [Row(21, MONA), Row(22, HUDA), Row(23, HUDA)]), BY_ASSIGNEE))
        {
            Server.ClearCalls();

            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(13, null, 1, Group: "1")));
            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, POLISH, 2, Group: "1")));

            MoveTaskForm[] sent = [.. Moves()];
            Assert.Equal([(13L, (long?)null), (11L, (long?)POLISH)], sent.Select(move => (move.TaskId, move.SectionId)));
            Assert.Equal((11L, false), (sent[0].NeighbourId, sent[0].IsAfterNeighbour));
            Assert.Contains((sent[1].NeighbourId, sent[1].IsAfterNeighbour), new (long?, bool)[] { (22L, true), (23L, false) });
        }
    }

    [Fact]
    public async Task A_section_without_the_task_s_group_takes_it_below_its_groups()
    {
        UseLanguage("en");

        foreach (IRenderedComponent<TaskArrangementBase> view in Arrangements(Holding([Row(11, HUDA)], [Row(21, MONA)]), BY_ASSIGNEE))
        {
            Server.ClearCalls();

            await view.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, POLISH, 1)));

            Assert.Equal((11L, POLISH), Moves().Select(move => (move.TaskId, move.SectionId!.Value)).Single());
        }
    }

    [Fact]
    public void An_arrow_key_on_a_handle_moves_a_task_among_those_of_its_group()
    {
        UseLanguage("en");
        IRenderedComponent<ListView> list = Render<ListView>(parameters => Grouped(parameters.Showing(Holding([Row(11, HUDA), Row(12, MONA), Row(13, HUDA)], [Row(21, MONA)])), BY_ASSIGNEE));

        list.Find("#task-handle-11").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        list.Find("#task-handle-12").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Equal([(11L, null, 13L), (12L, POLISH, 21L)], Moves().Select(move => (move.TaskId, move.SectionId, move.NeighbourId!.Value)));
    }

    [Theory]
    [InlineData("en", "Display", "Display: \u2068Group: \u2068Platform\u2069\u2069", "No grouping", "Assignee", "Status", "Due date", "Completed on")]
    [InlineData("ar", "العرض", "العرض: \u2068التجميع: \u2068Platform\u2069\u2069", "بدون تجميع", "المُسنَد إليه", "الحالة", "تاريخ الاستحقاق", "تاريخ الإكمال")]
    public void The_menu_offers_what_tasks_group_by_and_a_pick_stays_in_the_address(string code, string closed, string picked, params string[] fixedChoices)
    {
        UseLanguage(code);
        Serve(Holding([OnPlatform(11, 51)], []) with { GroupField = PLATFORMS });
        IRenderedComponent<ProjectPage> page = Show();
        Assert.Equal(closed, page.Find("#display-button").TextContent.Trim());

        page.Find("#display-button").Click();
        Assert.Equal([.. fixedChoices, "Platform"], page.FindAll("#display-menu button[id^=group-by-]").Select(choice => choice.TextContent.Trim()));
        AssertFitsAPhone(page);
        page.Find("#group-by-field-5").Click();

        page.WaitForAssertion(() => Assert.Equal(["Android 1"], Titles(page)));
        Assert.Contains($"by={PLATFORM}", Navigation.Uri);
        Assert.Equal(PLATFORM, ProjectLoads()[^1].GroupFieldId);
        Assert.Equal(picked, page.Find("#display-button").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?view=board")]
    public void A_saved_view_brings_its_grouping_back_and_a_page_without_it_differs(string address)
    {
        UseLanguage("en");
        ViewLayout layout = address.Length == 0 ? ViewLayout.List : ViewLayout.Board;
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default),
            new PageDefault(new SavedViewSummary(1, "Default", true, new SavedViewSettings { Layout = layout, Grouping = BY_ASSIGNEE }), true));
        Serve(Holding([Row(11, HUDA)], []));

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() => Assert.Equal(["Huda Zaid 1"], Titles(page)));
        Assert.Contains("by=Assignee", Navigation.Uri);
        page.Find("#display-button").Click();
        page.Find("#group-by-None").Click();

        Assert.Empty(Titles(page));
        Assert.Contains("by=none", Navigation.Uri);
        page.Find("#view-menu-toggle").Click();
        page.Find("#save-default").Click();
        SaveDefaultForm form = Assert.Single(Server.Sent<ISavedViewService, SaveDefaultForm>(service => service.SaveDefaultAsync(default!, default)));
        Assert.Equal((TaskGrouping.NONE, layout), (form.Settings.Grouping, form.Settings.Layout));
    }

    [Fact]
    public void A_field_the_project_no_longer_lists_groups_nothing()
    {
        UseLanguage("en");
        Serve(Holding([Row(11, HUDA)], []));
        Navigation.NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?by=99");

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal("Display", page.Find("#display-button").GetAttribute("aria-label"));
        Assert.Empty(Titles(page));
    }

    [Theory]
    [InlineData("en", "Section order", "Name", "Assignee", "Status", "Due date", "Created on")]
    [InlineData("ar", "ترتيب القسم", "الاسم", "المُسنَد إليه", "الحالة", "تاريخ الاستحقاق", "تاريخ الإنشاء")]
    public void Display_offers_the_new_orders(string code, params string[] offered)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#display-button").Click();
        List<string> choices = page.FindAll("#display-menu button[id^=task-sort-]").Select(choice => choice.TextContent.Trim()).ToList();

        Assert.Subset(choices.ToHashSet(), offered.ToHashSet());
        AssertFitsAPhone(page);
        page.Find("#task-sort-Assignee").Click();
        Assert.Equal(TaskSort.Assignee, ProjectLoads()[^1].Sort);
    }

    private static TaskRow Row(long id, PersonSummary? assignee = null) => new(id, $"Task {id}", WorkStatus.ToDo, 0, assignee);

    private static TaskRow InStatus(long id, WorkStatus status) => Row(id) with { Status = status };

    private static TaskRow Due(long id, DateOnly due) => Row(id) with { DueDate = due };

    private static TaskRow Closed(long id, DateTimeOffset at) => InStatus(id, WorkStatus.Done) with { ClosedAt = at };

    private static TaskRow OnPlatform(long id, long optionId) => Row(id) with { Facets = new TaskRowFacets([], [new TaskRowValue(PLATFORM, "chosen", null, optionId)]) };

    private static TaskRow OnDay(long id, DateOnly day) => Row(id) with { Facets = new TaskRowFacets([], [new TaskRowValue(SHIP_BY, null, null) { Date = day }]) };

    private static TaskRow Lasting(long id, int seconds) => Row(id) with { Facets = new TaskRowFacets([], [new TaskRowValue(EFFORT, null, null) { Seconds = seconds }]) };

    /// <summary>The project with <paramref name="loose" /> in no section and <paramref name="polish" /> in Polish, which lists a Dropdown and a Number field.</summary>
    private static ProjectDetail Holding(IReadOnlyList<TaskRow> loose, IReadOnlyList<TaskRow> polish) => DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [new SectionView(null, null, loose), new SectionView(POLISH, "Polish", polish)],
        Fields = [new FieldColumn(PLATFORM, "Platform", CustomFieldKind.Dropdown), new FieldColumn(POINTS, "Points", CustomFieldKind.Number)],
    };

    /// <summary>The headings of the groups with their counts, in the order they stand.</summary>
    private static IEnumerable<string> Titles<TView>(IRenderedComponent<TView> view) where TView : IComponent =>
        view.FindAll(".task-group-title").Select(title => string.Join(' ', title.Children.Select(part => part.TextContent.Trim())));

    /// <summary>The ids of the tasks in the order they stand.</summary>
    private static IEnumerable<long> Shown(IRenderedComponent<TaskArrangementBase> view) =>
        view.FindAll("[data-opens-task]").Select(task => long.Parse(task.GetAttribute("data-opens-task")!, CultureInfo.InvariantCulture));

    private IEnumerable<IRenderedComponent<TaskArrangementBase>> Arrangements(ProjectDetail detail, TaskGrouping grouping)
    {
        yield return Render<ListView>(parameters => Grouped(parameters.Showing(detail), grouping));
        yield return Render<Board>(parameters => Grouped(parameters.Showing(detail), grouping));
    }

    private void Grouped<TView>(ComponentParameterCollectionBuilder<TView> parameters, TaskGrouping grouping) where TView : TaskArrangementBase =>
        parameters.Add(view => view.Grouping, grouping).AddCascadingValue(_calendar);

    private void Serve(ProjectDetail detail) => Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), detail);

    private IEnumerable<MoveTaskForm> Moves() => Server.Sent<ITaskHomeService, MoveTaskForm>(service => service.MoveTaskAsync(default!, default));
}
