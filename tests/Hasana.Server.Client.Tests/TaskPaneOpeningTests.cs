using Bunit;
using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.Drafts;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Reading;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Setup;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Reading;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Opening a task asks Hasana once for all the pane shows, through the calls a browser makes.</summary>
public sealed class TaskPaneOpeningTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const string RENAMED = "Set up the new rig";
    private static readonly LiveItem TASK_ITEM = new(LiveItemKind.Task, TASK);

    private static readonly string READ_TASK = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync));

    /// <summary>What the pane asks for beside the combined read: what the whole workspace shares.</summary>
    private static readonly string[] SHARED_READS =
    [
        RemoteRoutes.RouteOf(nameof(IWorkingCalendarService), nameof(IWorkingCalendarService.GetCalendarSettingsAsync)),
        RemoteRoutes.RouteOf("IAttachmentService", "GetSizeLimitAsync"),
    ];

    private readonly StubChangeFeed _changes = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private readonly StubBrowserCopies _copies = new();

    public TaskPaneOpeningTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserCopies>(_copies);
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddScoped(_ => new EarlyAnswers(Server, _clock));
        Services.AddScoped<IRemoteServiceInvoker>(provider =>
            new CopiedReads(provider.GetRequiredService<EarlyAnswers>(), provider.GetRequiredService<IConnection>(), provider.GetRequiredService<IDeviceCopies>(), _clock));
        AnswerPane(DefaultServerAnswers.SETUP_TASK_DETAIL);
    }

    [Fact]
    public void A_task_is_asked_for_in_one_call_with_all_the_pane_shows()
    {
        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal((TASK, (long?)DefaultServerAnswers.LAUNCH), PanesAsked().Select(query => (query.TaskId, query.OpenedFromProjectId)).Single());
        Assert.Empty(ReadBesideThePane());
        Assert.NotEmpty(pane.FindAll("#task-feed li"));
    }

    [Fact]
    public void A_task_is_asked_for_before_the_calendar_answers()
    {
        Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));

        Render();

        Assert.Single(PanesAsked());
    }

    [Fact]
    public void A_task_is_asked_for_at_once_and_watched_from_when_that_read_began()
    {
        _changes.Held = new TaskCompletionSource();

        Render();

        Assert.Single(PanesAsked());
        Assert.Contains(new ReadItem(TASK_ITEM, _clock.GetTimestamp()), _changes.Reads);
    }

    [Fact]
    public void The_task_above_comes_with_the_same_call()
    {
        AnswerPane(DefaultServerAnswers.SKELETON_TASK_DETAIL, DefaultServerAnswers.SETUP_TASK_DETAIL);

        IRenderedComponent<TaskPane> pane = Show(DefaultServerAnswers.SKELETON_TASK_DETAIL.Id);

        Assert.Contains(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, pane.Markup);
        Assert.DoesNotContain(READ_TASK, Server.Routes);
    }

    [Fact]
    public void Without_the_combined_answer_each_part_of_the_pane_asks_for_itself()
    {
        Server.Fault<ITaskPaneService, TaskPaneReading>(service => service.GetPaneAsync(default!, default), new InvalidOperationException("The server failed."));

        IRenderedComponent<TaskPane> pane = Show();

        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, NameOn(pane));
        Assert.Contains(READ_TASK, Server.Routes);
    }

    [Fact]
    public async Task A_combined_answer_that_takes_long_is_not_waited_for()
    {
        Server.Hold<ITaskPaneService, TaskPaneReading>(service => service.GetPaneAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Render();
        Assert.DoesNotContain(READ_TASK, Server.Routes);

        await pane.InvokeAsync(() => _clock.Advance(EarlyAnswers.PATIENCE));

        pane.WaitForAssertion(() => Assert.Contains(READ_TASK, Server.Routes));
    }

    [Fact]
    public void A_refused_task_shows_as_missing_without_asking_again()
    {
        Server.Refuse<ITaskPaneService, TaskPaneReading>(service => service.GetPaneAsync(default!, default), Refusal.UnknownTask);

        IRenderedComponent<TaskPane> pane = Render();

        pane.WaitForAssertion(() => Assert.Contains("This task", pane.Find(".task-pane-body").TextContent));
        Assert.DoesNotContain(READ_TASK, Server.Routes);
    }

    [Fact]
    public async Task A_live_update_reads_the_task_anew()
    {
        IRenderedComponent<TaskPane> pane = Show();
        AnswerPane(DefaultServerAnswers.SETUP_TASK_DETAIL with { Name = RENAMED });

        await pane.InvokeAsync(() => _changes.RaiseAsync(TASK_ITEM));

        pane.WaitForAssertion(() => Assert.Equal(RENAMED, NameOn(pane)));
        Assert.Equal(2, PanesAsked().Count);
        Assert.Empty(ReadBesideThePane());
    }

    [Fact]
    public async Task A_live_update_shows_the_comments_added_elsewhere()
    {
        IRenderedComponent<TaskPane> pane = Show();
        Answer(PaneOf(DefaultServerAnswers.SETUP_TASK_DETAIL) with { Comments = [.. DefaultServerAnswers.COMMENTS, DefaultServerAnswers.COMMENTS[0] with { Id = 3, BodyHtml = "<p>Added elsewhere</p>" }] });

        await pane.InvokeAsync(() => _changes.RaiseAsync(TASK_ITEM));

        pane.WaitForAssertion(() => Assert.Contains("Added elsewhere", pane.Find("#task-feed").TextContent));
    }

    [Fact]
    public async Task A_change_made_in_the_pane_is_read_once_though_live_updates_tell_of_it_too()
    {
        IRenderedComponent<TaskPane> pane = Show();
        TaskCompletionSource<object?> liking = Server.Hold<ILikeService>(service => service.SetLikeAsync(default!, default));
        Task pressed = pane.Find("#like-task").ClickAsync(new MouseEventArgs());
        Task told = pane.InvokeAsync(() => Task.WhenAll(_changes.RaiseAsync(TASK_ITEM), _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH))));
        Assert.Single(PanesAsked());

        liking.SetResult(null);
        await pressed;
        while (!told.IsCompleted)
        {
            await pane.InvokeAsync(() => _clock.Advance(SharedRefresh.SETTLING));
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Xunit.TestContext.Current.CancellationToken);
        }

        Assert.Equal(2, PanesAsked().Count);
        Assert.Equal([RemoteRoutes.RouteOf(nameof(ILikeService), nameof(ILikeService.SetLikeAsync))], ReadBesideThePane());
    }

    [Fact]
    public async Task A_draft_changed_elsewhere_before_the_composer_read_it_is_read_anew()
    {
        TaskCompletionSource<CalendarSettings> calendar = Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));
        IRenderedComponent<TaskPane> pane = Render();

        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, DefaultServerAnswers.ADMIN.Id)));
        calendar.SetResult(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"));

        pane.WaitForAssertion(() => Assert.Single(Server.CallsTo<IDraftService>(service => service.GetDraftAsync(default, default))));
    }

    [Fact]
    public async Task An_older_answer_does_not_replace_a_newer_one()
    {
        TaskCompletionSource<TaskPaneReading> opening = Server.Hold<ITaskPaneService, TaskPaneReading>(service => service.GetPaneAsync(default!, default));
        IRenderedComponent<TaskPane> pane = Render();
        AnswerPane(DefaultServerAnswers.SETUP_TASK_DETAIL with { Name = RENAMED });
        await pane.InvokeAsync(() => _changes.RaiseAsync(TASK_ITEM));
        pane.WaitForAssertion(() => Assert.Equal(RENAMED, NameOn(pane)));

        opening.SetResult(PaneOf(DefaultServerAnswers.SETUP_TASK_DETAIL));
        await WaitUntilOpenedAsync(pane);

        Assert.Equal(RENAMED, NameOn(pane));
    }

    [Fact]
    public async Task What_came_with_the_combined_answer_is_stored_on_the_device()
    {
        IRenderedComponent<TaskPane> pane = Show();
        await Services.GetRequiredService<IDeviceCopies>().BelongToAsync(DefaultServerAnswers.ADMIN.Id);

        Services.GetRequiredService<ITaskPaneOpening>().Begin(new TaskPaneQuery { TaskId = TASK });
        await Services.GetRequiredService<ITaskService>().GetTaskAsync(TASK, Xunit.TestContext.Current.CancellationToken);

        pane.WaitForAssertion(() => Assert.Contains(_copies.Answers.Keys, key => key.Contains(READ_TASK, StringComparison.Ordinal)));
        Assert.DoesNotContain(READ_TASK, Server.Routes);
    }

    private static string? NameOn(IRenderedComponent<TaskPane> pane) => pane.Find("#task-name").GetAttribute("value");

    private IReadOnlyList<TaskPaneQuery> PanesAsked() => Server.Sent<ITaskPaneService, TaskPaneQuery>(service => service.GetPaneAsync(default!, default));

    /// <summary>The routes called beside that of the pane, but those that note a visit.</summary>
    private IEnumerable<string> ReadBesideThePane() =>
        Server.Routes.Where(route => !ReadRoutes.IsNote(route)).Except([RemoteRoutes.RouteOf(nameof(ITaskPaneService), nameof(ITaskPaneService.GetPaneAsync)), .. SHARED_READS]);

    /// <summary>Has the combined read answer <paramref name="task" />, below <paramref name="parent" />.</summary>
    private void AnswerPane(TaskDetail task, TaskDetail? parent = null) => Answer(PaneOf(task, parent));

    private void Answer(TaskPaneReading reading) => Server.Answer<ITaskPaneService, TaskPaneReading>(service => service.GetPaneAsync(default!, default), reading);

    private static TaskPaneReading PaneOf(TaskDetail task, TaskDetail? parent = null) => new()
    {
        Task = task,
        Parent = parent,
        SubtaskRights = [],
        Assignable = [],
        Destinations = [],
        RecentAssignees = [],
        RequestOptions = new ReviewRequestOptions([], [], [], [], []),
        TagChoices = DefaultServerAnswers.TAG_CHOICES,
        Projects = Array.Empty<ProjectSummary>(),
        Teams = DefaultServerAnswers.TEAM_LIST,
        RecordedDecisions = Array.Empty<RecordedDecisionSummary>(),
        Comments = DefaultServerAnswers.COMMENTS,
        Activity = TaskActivityAnswers.LatestOf([]),
        Draft = new FoundDraft(null),
    };

    /// <summary>Waits until <paramref name="pane" /> took the answer to its first read, after which it counts the task among the recent ones.</summary>
    private async Task WaitUntilOpenedAsync(IRenderedComponent<TaskPane> pane)
    {
        IRecentItems recent = Services.GetRequiredService<IRecentItems>();
        while ((await pane.InvokeAsync(() => recent.ReadAsync(DefaultServerAnswers.ADMIN.Id))).Count == 0)
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Xunit.TestContext.Current.CancellationToken);
    }

    private IRenderedComponent<TaskPane> Show(long taskId = TASK) => WaitUntilEditable(Render(taskId));

    private IRenderedComponent<TaskPane> Render(long taskId = TASK) =>
        RenderSignedIn<TaskPane>(DefaultServerAnswers.ADMIN, parameters => parameters.Add(pane => pane.TaskId, taskId).Add(pane => pane.ProjectId, DefaultServerAnswers.LAUNCH));
}
