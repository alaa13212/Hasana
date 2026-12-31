using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.HomePages;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Domain.HomePages;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Application.Projects;
using Hasana.Server.Client.Selecting;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The menu of a task on the pages that list tasks without selecting them, and on a person's page.</summary>
public sealed class TaskMenuScreenTests : ShortcutContextBase
{
    private const string UNDO = "#undo-button";

    private static readonly DateOnly TODAY = DateOnly.FromDateTime(DefaultServerAnswers.POSTED.UtcDateTime);
    private static readonly TaskRow ROW = new(TASK, "Set up the rig", WorkStatus.ToDo, 0, DueDate: TODAY);

    private readonly StubBrowserSelecting _mouse = new();
    private readonly TaskCompletionSource<TaskDetail> _reading;

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public TaskMenuScreenTests()
    {
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        _reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
    }

    [Fact]
    public async Task On_Home_a_task_is_completed_from_its_menu_with_Undo_offered_at_once()
    {
        IRenderedComponent<Home> page = ShowHome();
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        Assert.Equal(["home"], _mouse.MenusWithin);
        Assert.Equal($"{TASK}", page.Find($"#deadline-task-{TASK}-row .row-link").GetAttribute("data-opens-task"));

        await CompleteAsync(page, $"deadline-task-{TASK}-row");

        message.WaitForElement(UNDO);
        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#deadline-task-{TASK}-row")));
        Assert.Empty(Statuses());
        Assert.Null(Keyboard.Highlighted);

        _reading.SetResult(MINE_TO_CHANGE with { Status = WorkStatus.ToDo });

        page.WaitForAssertion(() => Assert.Equal([WorkStatus.Done], Statuses()));
    }

    [Fact]
    public async Task On_Home_a_menu_that_is_dismissed_returns_to_its_task()
    {
        IRenderedComponent<Home> page = ShowHome();
        _ = AskAsync(page, $"deadline-task-{TASK}-row");
        page.WaitForElement($"#{RowMenu.ID} .btn");

        await page.Find("[data-menu-backdrop]").ClickAsync();

        Assert.Empty(page.FindAll(".row-menu"));
        Assert.Null(Keyboard.Highlighted);
    }

    [Theory]
    [InlineData("calendar", "calendar")]
    [InlineData("timeline", "timeline-scroll")]
    public async Task A_dated_view_tells_the_actions_of_a_task_at_once(string view, string within)
    {
        Navigation.NavigateTo(view == "calendar" ? ProjectLink.CalendarPathOf(DefaultServerAnswers.LAUNCH) : ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        ShowKeys();
        IRenderedComponent<ProjectPage> page = ShowProject(_ => ROW);
        page.WaitForElement($"[data-opens-task='{TASK}']");
        page.WaitForAssertion(() => Assert.Contains(within, _mouse.MenusWithin));

        _ = AskAsync(page, $"{view}-task-{TASK}");

        page.WaitForElement("#row-menu-act-MarkComplete");
        Assert.NotEmpty(page.FindAll($"#{RowMenu.ID} .placeholder-row"));
        _ = page.InvokeAsync(() => page.Find("#row-menu-act-ShortcutCommentOnTask").Click());

        page.WaitForAssertion(() => Assert.Equal(TASK, page.FindComponent<OpenTaskPane>().Instance.TaskId));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task On_a_persons_page_a_row_tells_whether_its_task_is_the_readers_to_change(bool canChange, int count)
    {
        Server.Answer<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default),
            new PersonDetail(7, "Sara Nasser", false, [], [new PersonTaskGroup(PersonTaskGroupKind.ThisWeek, [new PersonTaskRow(ROW, DefaultServerAnswers.LAUNCH, "Launch", canChange)])], []));
        ShowKeys();
        IRenderedComponent<PersonPage> page = RenderSignedIn<PersonPage>(ME, parameters => parameters.Add(person => person.PersonId, 7));
        page.WaitForAssertion(() => Assert.Equal([$"person-task-{TASK}"], _mouse.RowIds));

        _ = AskAsync(page, $"person-task-{TASK}");

        page.WaitForElement("#row-menu-act-CopyTaskLink");
        Assert.Equal(count, page.FindAll("#row-menu-act-MarkComplete").Count);
    }

    private IRenderedComponent<Home> ShowHome()
    {
        ShowKeys();
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), new WidgetArrangement([new WidgetPlace(WidgetKind.UpcomingDeadlines, true)], true));
        WidgetDeadline deadline = WidgetDeadline.OfTask(ROW, new WidgetDeadlineTask("Art", "Launch", true) { ProjectId = DefaultServerAnswers.LAUNCH });
        Server.Answer<IWidgetDeadlinesService, WidgetDeadlines>(service => service.GetAsync(default!, default), new WidgetDeadlines(true, [deadline], 1, 0, 0));
        IRenderedComponent<Home> page = RenderSignedIn<Home>(ME);
        page.WaitForElement($"#deadline-task-{TASK}-row");
        return page;
    }

    private async Task CompleteAsync<TPage>(IRenderedComponent<TPage> page, string elementId) where TPage : IComponent
    {
        _ = AskAsync(page, elementId);
        page.WaitForElement("#row-menu-act-MarkComplete");
        Assert.Equal(elementId, Keyboard.Highlighted);
        await Task.Yield();
        _ = page.InvokeAsync(() => page.Find("#row-menu-act-MarkComplete").Click());
    }

    private Task AskAsync<TPage>(IRenderedComponent<TPage> page, string elementId) where TPage : IComponent =>
        page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace(elementId, 10, 20) { TaskId = TASK }));
}
