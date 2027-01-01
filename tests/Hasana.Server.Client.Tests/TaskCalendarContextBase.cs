using Bunit;
using Hasana.Application.Calendar;
using Hasana.Application.Filtering;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Renders a page whose Calendar view shows tasks of several projects, on Tuesday 8 December 2026.</summary>
public abstract class TaskCalendarContextBase : LocalisedContextBase
{
    protected const long SKETCH = 20;
    protected const long CAPE = 21;
    protected const long FIXED = 22;
    protected const long SOMEDAY = 23;
    protected const long SPRING = 71;
    protected const string THIS_WEEK = "calendar-2026-12-06";

    protected static readonly DateOnly NINTH = new(2026, 12, 9);
    protected static readonly DateOnly TENTH = new(2026, 12, 10);

    /// <summary>The filter by the status Done, as an address holds it.</summary>
    protected static readonly string FILTER_DONE = Uri.EscapeDataString(FilterAddress.Write(new FilterGroup
    {
        Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [nameof(WorkStatus.Done)] }],
    })!);

    /// <summary>The tasks of two projects: a bar, a subtask, one whose dates stay and one with no dates.</summary>
    protected static readonly IReadOnlyList<CalendarTaskView> TASKS =
    [
        Shown(new TaskRow(SKETCH, "Sketch the hero", WorkStatus.InProgress, 0, StartDate: new DateOnly(2026, 12, 7), DueDate: NINTH)),
        Shown(new TaskRow(CAPE, "Cape", WorkStatus.ToDo, 0, DueDate: NINTH)) with { ProjectId = 72, ProjectName = "الحملة", ParentName = "Hero costume" },
        Shown(new TaskRow(FIXED, "Light the set", WorkStatus.ToDo, 0, DueDate: NINTH)) with { DateRights = new TaskDateRights(FIXED, false, false, "Lighting") },
        Shown(new TaskRow(SOMEDAY, "Someday", WorkStatus.ToDo, 0)),
    ];

    private protected StubBrowserDragging Dragging { get; } = new();

    private protected StubBrowserElements Elements { get; } = new();

    private protected StubBrowserDocument Document { get; } = new();

    private protected StubChangeFeed Feed { get; } = new();

    private protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    protected TaskCalendarContextBase()
    {
        Services.AddSingleton<IBrowserDragging>(Dragging);
        Services.AddSingleton<IBrowserElements>(Elements);
        Services.AddSingleton<IBrowserDocument>(Document);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(Feed);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult { Due = new DateMove(NINTH, TENTH) });
    }

    /// <summary>Checks that a page whose organisation calendar cannot be read fails to load, and loads once it can be.</summary>
    private protected async Task AssertFailsWithoutCalendarAsync<TPage>(Func<IRenderedComponent<TPage>> show) where TPage : IComponent
    {
        Server.Fault<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default), new HttpRequestException("The network is down."));
        InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => show());
        Assert.Contains("working calendar", failure.Message);

        Server.Answer<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default), new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"));
        await DisposeComponentsAsync();
        Assert.NotEmpty(show().FindAll("#calendar"));
    }

    /// <summary>Checks that the page says with <paramref name="shown" /> that its filter shows completed tasks, while Incomplete stays picked.</summary>
    private protected static async Task AssertCompletedAskedAsync<TPage>(IRenderedComponent<TPage> page, string shown) where TPage : IComponent
    {
        Assert.Equal(shown, page.Find("#show-tasks-button").TextContent.Trim());
        await page.Find("#show-tasks-button").ClickAsync();
        Assert.True(page.Find("#task-filter-Incomplete").HasAttribute("checked"));
        Assert.Equal(shown, page.Find("#task-filter-asked").TextContent);
    }

    /// <summary>The names in a week or list, in order.</summary>
    protected static IEnumerable<string> Names<TPage>(IRenderedComponent<TPage> page, string within) where TPage : IComponent =>
        page.FindAll($"{within} .timeline-task-name").Select(name => name.TextContent.Trim());

    /// <summary>The project named on each task of the month, in order.</summary>
    protected static IEnumerable<string> ProjectMarks<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent =>
        page.FindAll("#calendar .task-project-mark").Select(mark => mark.TextContent.Trim());

    /// <summary>The ids of the tasks the calendar lets the reader drag.</summary>
    protected static IEnumerable<string?> Draggable<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent =>
        page.FindAll("#calendar [data-calendar-task]:not([data-timeline-fixed])").Select(task => task.GetAttribute("data-calendar-task"));

    /// <summary><paramref name="row" /> in the Spring release project, with dates the reader may change.</summary>
    protected static CalendarTaskView Shown(TaskRow row) => new(row)
    {
        ProjectId = SPRING,
        ProjectName = "Spring release",
        DateRights = new TaskDateRights(row.Id, true, true, "Art"),
        CanChange = true,
    };

    /// <summary>Letting a task go on <paramref name="day" />, held by its Due date.</summary>
    private protected static CalendarDrag Drop(long taskId, DateOnly day) =>
        new(taskId, TimelineDragStage.Dropped, TASKS.Single(shown => shown.Task.Id == taskId).Task.DueDate?.DayNumber, day.DayNumber, new TimelinePoint(500, 300));

    private protected Task DragAsync<TPage>(IRenderedComponent<TPage> page, CalendarDrag drag) where TPage : IComponent => page.InvokeAsync(() => Dragging.DragOnCalendarAsync(drag));

    /// <summary>What the list of the first day with no task says.</summary>
    protected static string EmptyDayText<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent => page.Find("#calendar-phone .empty-line").TextContent.Trim();

    protected IReadOnlyList<ChangeDatesForm> SentDates() => Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default));

    /// <summary>Renders the page as an ordinary member sees it.</summary>
    protected IRenderedComponent<TPage> ShowPage<TPage>(Action<ComponentParameterCollectionBuilder<TPage>>? page = null) where TPage : IComponent =>
        RenderSignedIn(new SignedInPerson(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true), page);
}
