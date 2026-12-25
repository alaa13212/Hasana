using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TaskShortcutTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly SignedInPerson ME = new(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true);
    private static readonly PersonSummary MYSELF = new(1, "Huda", "me@alnoor.example");
    private static readonly PersonSummary OTHER = new(2, "Omar", "omar@alnoor.example");

    /// <summary>A task on which the person may do everything.</summary>
    private static readonly TaskDetail MINE_TO_CHANGE = DefaultServerAnswers.SETUP_TASK_DETAIL with { CanEditDueDate = true, CanReturn = true };

    /// <summary>A task the person may only read.</summary>
    private static readonly TaskDetail READ_ONLY = MINE_TO_CHANGE with { CanEdit = false, CanAssign = false, CanEditDueDate = false, CanReturn = false, CanAddToProject = false, CanFollow = false };

    private static readonly WorkReviewView ENDED_REVIEW = new(ReviewOutcome.Pending, false, []);

    private readonly StubBrowserShortcuts _keyboard = new();
    private readonly StubBrowserElements _elements = new();
    private IRenderedComponent<ShortcutKeys> _keys = null!;

    private string Said => _keys.Find("#shortcut-message").TextContent.Trim();

    public TaskShortcutTests()
    {
        Services.AddSingleton<IBrowserShortcuts>(_keyboard);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [MYSELF, OTHER]);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), [new TeamChoice(5, "Engineering", [])]);
        Answer(MINE_TO_CHANGE);
    }

    [Theory]
    [InlineData(Shortcut.AssignTask, "#task-assignee-menu")]
    [InlineData(Shortcut.SetTaskDates, "#task-due-date-menu")]
    [InlineData(Shortcut.DescribeTask, "#task-form")]
    [InlineData(Shortcut.TagTask, "#tag-choices")]
    public async Task A_letter_opens_the_control_a_click_opens(Shortcut key, string opened)
    {
        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.Empty(pane.FindAll(opened));

        await _keyboard.PressAsync(key);

        pane.WaitForElement(opened);
        Assert.Empty(Said);
    }

    [Theory]
    [InlineData(Shortcut.CommentOnTask, "comment-body")]
    [InlineData(Shortcut.AddSubtask, "subtask-name")]
    [InlineData(Shortcut.DescribeTask, "task-description")]
    public async Task A_letter_that_starts_writing_goes_to_the_box(Shortcut key, string box)
    {
        IRenderedComponent<TaskPane> pane = ShowPane();

        await _keyboard.PressAsync(key);

        pane.WaitForAssertion(() => Assert.Contains(box, _elements.Focused));
        Assert.NotNull(pane.Find($"#{box}"));
    }

    [Theory]
    [InlineData(Shortcut.AddSubtaskSection, "new-subtask-section")]
    [InlineData(Shortcut.AddToProject, "add-home")]
    public async Task A_letter_opens_the_dialog_a_click_opens(Shortcut key, string dialog)
    {
        IRenderedComponent<TaskPane> pane = ShowPane();

        await _keyboard.PressAsync(key);

        Assert.Equal([dialog], _elements.OpenedDialogs);
        Assert.NotNull(pane.Find($"dialog#{dialog}"));
    }

    [Fact]
    public async Task T_adds_the_first_tag_too_and_H_opens_Hand_off_from_the_menu()
    {
        Answer(MINE_TO_CHANGE with { Tags = [] });
        IRenderedComponent<TaskPane> pane = ShowPane();

        await _keyboard.PressAsync(Shortcut.TagTask);
        pane.WaitForElement("#task-addable #tag-choices");
        await _keyboard.PressAsync(Shortcut.HandOffTask);

        pane.WaitForAssertion(() => Assert.Equal(["add-tag-button", "task-actions-button", "hand-off-task-open"], _elements.Pressed));
        Assert.NotNull(pane.Find("dialog#hand-off-task"));
    }

    [Fact]
    public async Task M_assigns_the_task_to_the_person_though_another_has_it_and_says_when_it_is_already_theirs()
    {
        Answer(MINE_TO_CHANGE with { Assignee = OTHER });
        ShowPane();
        Answer(MINE_TO_CHANGE with { Assignee = MYSELF });

        await _keyboard.PressAsync(Shortcut.AssignToMe);
        await _keyboard.PressAsync(Shortcut.AssignToMe);

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal((TASK, 1L), (sent.TaskId, sent.PersonId));
        Assert.Equal("This task is already assigned to you.", Said);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task M_claims_an_Intake_item_only_where_claiming_is_allowed(bool canClaim)
    {
        Answer(READ_ONLY with { Triage = new TriageRights(CanTriage: false, CanClaim: canClaim) });
        ShowPane();

        await _keyboard.PressAsync(Shortcut.AssignToMe);

        Assert.Equal(canClaim ? [TASK] : [], Server.Sent<IIntakeService, long>(service => service.ClaimAsync(0, default)));
        Assert.Equal(canClaim ? string.Empty : "Not available to you here: Assign to me, or Claim.", Said);
    }

    [Fact]
    public async Task F_and_L_follow_and_like_and_take_both_back()
    {
        ShowPane();
        Answer(MINE_TO_CHANGE with { IsFollowing = true, Likes = new LikesView(["Huda"], true) });

        foreach (Shortcut key in new[] { Shortcut.FollowTask, Shortcut.LikeTask, Shortcut.FollowTask, Shortcut.LikeTask })
            await _keyboard.PressAsync(key);

        Assert.Single(Server.CallsTo<IFollowerService>(service => service.FollowTaskAsync(0, default)));
        Assert.Single(Server.CallsTo<IFollowerService>(service => service.UnfollowTaskAsync(0, default)));
        Assert.Equal([false, false], Server.Sent<ILikeService, LikeForm>(service => service.SetLikeAsync(default!, default)).Select(form => form.IsLiked));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo, WorkStatus.Done)]
    [InlineData(WorkStatus.InProgress, WorkStatus.Done)]
    [InlineData(WorkStatus.Done, WorkStatus.ToDo)]
    public async Task Ctrl_Enter_completes_the_task_or_takes_it_back_to_To_do(WorkStatus from, WorkStatus to)
    {
        Answer(MINE_TO_CHANGE with { Status = from });
        ShowPane();

        await _keyboard.PressAsync(Shortcut.CompleteTask);

        Assert.Equal([to], Statuses());
    }

    [Fact]
    public async Task Ctrl_Enter_asks_first_when_the_task_waits_on_open_ones()
    {
        Answer(MINE_TO_CHANGE with { Dependencies = Blocked() });
        IRenderedComponent<TaskPane> pane = ShowPane();

        await _keyboard.PressAsync(Shortcut.CompleteTask);

        Assert.NotNull(pane.Find("#task-status-warning"));
        Assert.Empty(Statuses());
    }

    [Theory]
    [InlineData("en", WorkStatus.InReview, Refusal.ReviewOrDecisionOpen, "This task has an open review or decision. Answer it, resubmit it or withdraw it before changing the status.")]
    [InlineData("en", WorkStatus.Approved, Refusal.ClosedByReviewNotReopened, "A task a review closed is not reopened by hand. Ask a new review round to change its status.")]
    [InlineData("en", WorkStatus.InProgress, Refusal.RejectedWorkNotCompleted, null)]
    [InlineData("ar", WorkStatus.InReview, Refusal.ReviewOrDecisionOpen, null)]
    public async Task On_a_task_its_review_holds_Ctrl_Enter_says_why_it_cannot_and_the_button_is_left_out(string code, WorkStatus status, Refusal why, string? words)
    {
        UseLanguage(code);
        Answer(MINE_TO_CHANGE with { Status = status, Review = ENDED_REVIEW, CompletionRefusal = why });
        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.Empty(pane.FindAll("#pane-complete"));

        await _keyboard.PressAsync(Shortcut.CompleteTask);

        if (words is not null)
            Assert.Equal(words, Said);
        else if (code == "ar")
            Assert.Matches(@"\p{IsArabic}", Said);
        else
            Assert.StartsWith("This work was rejected.", Said, StringComparison.Ordinal);

        Assert.Empty(Statuses());
    }

    [Theory]
    [InlineData(WorkStatus.InProgress, WorkStatus.Done)]
    [InlineData(WorkStatus.Done, WorkStatus.ToDo)]
    public async Task On_a_task_whose_review_has_ended_the_key_and_the_button_complete_it_or_take_it_back(WorkStatus from, WorkStatus to)
    {
        Answer(MINE_TO_CHANGE with { Status = from, Review = ENDED_REVIEW });
        IRenderedComponent<TaskPane> pane = ShowPane();

        await _keyboard.PressAsync(Shortcut.CompleteTask);
        await pane.Find("#pane-complete").ClickAsync(new MouseEventArgs());

        Assert.Equal([to, to], Statuses());
        Assert.Empty(Said);
    }

    [Theory]
    [InlineData(Shortcut.FollowTask)]
    [InlineData(Shortcut.LikeTask)]
    [InlineData(Shortcut.CompleteTask)]
    public async Task The_second_of_two_quick_presses_takes_the_first_back(Shortcut key)
    {
        ShowPane();
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));

        Task first = _keyboard.PressAsync(key);
        Task second = _keyboard.PressAsync(key);
        reading.SetResult(MINE_TO_CHANGE with { Status = WorkStatus.Done, IsFollowing = true, Likes = new LikesView(["Huda"], true) });
        await Task.WhenAll(first, second);

        switch (key)
        {
            case Shortcut.FollowTask:
                Assert.Single(Server.CallsTo<IFollowerService>(service => service.FollowTaskAsync(0, default)));
                Assert.Single(Server.CallsTo<IFollowerService>(service => service.UnfollowTaskAsync(0, default)));
                break;
            case Shortcut.LikeTask:
                Assert.Equal([true, false], Server.Sent<ILikeService, LikeForm>(service => service.SetLikeAsync(default!, default)).Select(form => form.IsLiked));
                break;
            default:
                Assert.Equal([WorkStatus.Done, WorkStatus.ToDo], Statuses());
                break;
        }
    }

    [Theory]
    [InlineData("en", Shortcut.CompleteTask, "Not available to you here: Mark complete, or back to To do.")]
    [InlineData("en", Shortcut.AssignTask, "Not available to you here: Pick the assignee.")]
    [InlineData("en", Shortcut.AssignToMe, "Not available to you here: Assign to me, or Claim.")]
    [InlineData("en", Shortcut.SetTaskDates, "Not available to you here: Set the dates.")]
    [InlineData("en", Shortcut.DescribeTask, "Not available to you here: Edit the description.")]
    [InlineData("en", Shortcut.AddSubtask, "Not available to you here: Add a subtask.")]
    [InlineData("en", Shortcut.AddSubtaskSection, "Not available to you here: Add a section to the subtasks of the open task.")]
    [InlineData("en", Shortcut.TagTask, "Not available to you here: Add a tag.")]
    [InlineData("en", Shortcut.AddToProject, "Not available to you here: Add to a project.")]
    [InlineData("en", Shortcut.FollowTask, "Not available to you here: Follow, or stop following.")]
    [InlineData("en", Shortcut.HandOffTask, "Not available to you here: Hand off to another team.")]
    [InlineData("ar", Shortcut.HandOffTask, "غير متاح لك هنا: تسليم لفريق آخر.")]
    public async Task A_key_for_what_is_not_the_persons_to_do_says_so_and_changes_nothing(string code, Shortcut key, string words)
    {
        UseLanguage(code);
        Answer(READ_ONLY);
        IRenderedComponent<TaskPane> pane = ShowPane();
        string before = pane.Markup;

        await _keyboard.PressAsync(key);

        Assert.Equal(words, Said);
        Assert.Equal(before, pane.Markup);
        Assert.Empty(_elements.Pressed);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public async Task T_and_P_say_so_when_there_is_no_tag_or_project_to_add()
    {
        Server.Answer<ITagService, TaskTagChoices>(service => service.GetTaskTagChoicesAsync(default!, default), new TaskTagChoices([], null));
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), []);
        ShowPane();

        await _keyboard.PressAsync(Shortcut.TagTask);
        Assert.Equal("Not available to you here: Add a tag.", Said);
        await _keyboard.PressAsync(Shortcut.AddToProject);
        Assert.Equal("Not available to you here: Add to a project.", Said);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public async Task What_the_server_refuses_shows_in_the_pane_and_for_a_row_as_a_message()
    {
        Server.Refuse<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default), Refusal.RequiredDecisionOpen);
        IRenderedComponent<TaskPane> pane = ShowPane();
        await _keyboard.PressAsync(Shortcut.CompleteTask);
        Assert.Equal("A required decision request is still open on this task.", pane.Find("#task-pane [role=alert]").TextContent.Trim());

        await DisposeComponentsAsync();
        await ShowRowAsync();
        await _keyboard.PressAsync(Shortcut.CompleteTask);

        Assert.Equal("A required decision request is still open on this task.", Said);
    }

    [Fact]
    public async Task A_key_pressed_while_the_task_is_read_waits_for_it()
    {
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        ShowKeys();
        IRenderedComponent<TaskPane> pane = Clicking(RenderSignedIn<TaskPane>(ME, parameters => parameters.Add(opened => opened.TaskId, TASK)));

        await _keyboard.PressAsync(Shortcut.AssignTask);
        Assert.Empty(_elements.Pressed);
        reading.SetResult(MINE_TO_CHANGE);

        pane.WaitForElement("#task-assignee-menu");
    }

    [Fact]
    public async Task Every_key_pressed_while_the_task_is_read_runs_in_order_once_it_shows()
    {
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        ShowKeys();
        IRenderedComponent<TaskPane> pane = Clicking(RenderSignedIn<TaskPane>(ME, parameters => parameters.Add(opened => opened.TaskId, TASK)));

        await _keyboard.PressAsync(Shortcut.SetTaskDates);
        await _keyboard.PressAsync(Shortcut.CommentOnTask);
        reading.SetResult(MINE_TO_CHANGE);

        pane.WaitForElement("#task-due-date-menu");
        pane.WaitForAssertion(() => Assert.Contains("comment-body", _elements.Focused));
    }

    [Theory]
    [InlineData("en", "Not available to you here: Follow, or stop following.")]
    [InlineData("ar", null)]
    public async Task On_a_task_that_is_not_found_a_key_says_so_and_never_runs_when_access_returns(string code, string? words)
    {
        UseLanguage(code);
        StubChangeFeed changes = new();
        Services.AddSingleton<IChangeFeed>(changes);
        TaskCompletionSource<TaskDetail> reading = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        ShowKeys();
        IRenderedComponent<TaskPane> pane = Clicking(RenderSignedIn<TaskPane>(ME, parameters => parameters.Add(opened => opened.TaskId, TASK)));
        await _keyboard.PressAsync(Shortcut.LikeTask);
        reading.SetException(new RefusedException(Refusal.UnknownTask));
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll(".loading")));
        Assert.Empty(Said);

        await _keyboard.PressAsync(Shortcut.FollowTask);

        if (words is null)
            Assert.Matches(@"\p{IsArabic}", Said);
        else
            Assert.Equal(words, Said);

        await pane.InvokeAsync(() => changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        pane.WaitForElement("#pane-complete");
        Assert.Empty(Server.CallsTo<ILikeService>(service => service.SetLikeAsync(default!, default)));
        Assert.Empty(Server.CallsTo<IFollowerService>(service => service.FollowTaskAsync(0, default)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_key_on_a_row_whose_pane_is_opening_acts_in_that_pane_and_not_the_next_time(bool isQuick)
    {
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();
        TaskCompletionSource<TaskDetail> row = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        TaskCompletionSource<TaskDetail> pane = Server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));

        Task first = _keyboard.PressAsync(Shortcut.SetTaskDates);
        Task second = _keyboard.PressAsync(isQuick ? Shortcut.LikeTask : Shortcut.CommentOnTask);
        row.SetResult(MINE_TO_CHANGE);
        await Task.WhenAll(first, second);
        pane.SetResult(MINE_TO_CHANGE);

        page.WaitForElement("#task-pane #task-due-date-menu");
        if (isQuick)
            page.WaitForAssertion(() => Assert.Single(Server.CallsTo<ILikeService>(service => service.SetLikeAsync(default!, default))));
        else
            page.WaitForAssertion(() => Assert.Contains("comment-body", _elements.Focused));

        Assert.Null(Services.GetRequiredService<IShortcuts>().TakeAwaited(TASK));
    }

    [Theory]
    [InlineData(Shortcut.AssignTask, "#task-assignee-menu")]
    [InlineData(Shortcut.DescribeTask, "#task-form")]
    public async Task For_a_highlighted_row_the_pane_opens_first_when_an_answer_is_needed(Shortcut key, string opened)
    {
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();
        Assert.Empty(page.FindAll("#task-pane"));

        await _keyboard.PressAsync(key);

        page.WaitForElement($"#task-pane {opened}");
    }

    [Fact]
    public async Task For_a_highlighted_row_what_asks_nothing_is_done_without_the_pane_and_said()
    {
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();
        int loads = ProjectLoads().Count;

        await _keyboard.PressAsync(Shortcut.CompleteTask);
        Assert.Equal([WorkStatus.Done], Statuses());
        Assert.True(ProjectLoads().Count > loads);

        await _keyboard.PressAsync(Shortcut.AssignToMe);
        Assert.Single(Server.CallsTo<ITaskService>(service => service.AssignTaskAsync(default!, default)));

        await _keyboard.PressAsync(Shortcut.FollowTask);
        Assert.Equal("You now follow \u2068Set up the rig\u2069.", Said);

        await _keyboard.PressAsync(Shortcut.LikeTask);
        Assert.Equal("You liked \u2068Set up the rig\u2069.", Said);

        await _keyboard.PressAsync(Shortcut.AddSubtaskSection);
        Assert.Empty(page.FindAll("#task-pane"));
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public async Task For_a_highlighted_row_that_waits_on_open_tasks_the_question_is_asked_in_the_pane()
    {
        Answer(MINE_TO_CHANGE with { Dependencies = Blocked() });
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();

        await _keyboard.PressAsync(Shortcut.CompleteTask);

        page.WaitForElement("#task-pane #task-status-warning");
        Assert.Empty(Statuses());
    }

    [Fact]
    public async Task For_a_row_that_is_not_the_persons_to_change_the_key_says_so_and_opens_nothing()
    {
        Answer(READ_ONLY);
        IRenderedComponent<ProjectPage> page = await ShowRowAsync();

        await _keyboard.PressAsync(Shortcut.AssignTask);

        Assert.Equal("Not available to you here: Pick the assignee.", Said);
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Fact]
    public async Task With_nothing_open_or_highlighted_the_letters_do_nothing()
    {
        ShowKeys();
        ShowProject();

        await _keyboard.PressAsync(Shortcut.CompleteTask);
        await _keyboard.PressAsync(Shortcut.AssignTask);

        Assert.Empty(Said);
        Assert.Empty(Statuses());
    }

    [Fact]
    public async Task E_archives_the_highlighted_item_and_goes_on_to_the_next()
    {
        ShowInbox(InboxView.All);
        await _keyboard.PressAsync(Shortcut.NextRow);
        Server.Answer<IInboxService, InboxQueue, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default),
            queue => queue == InboxQueue.AssignedToMe ? [DefaultServerAnswers.INBOX_ITEMS[1]] : []);

        await _keyboard.PressAsync(Shortcut.ArchiveItem);

        Assert.Equal([1L], Server.Sent<IInboxService, long>(service => service.ArchiveAsync(0, default)));
        Assert.Equal("inbox-item-2", _keyboard.Highlighted);
    }

    [Fact]
    public async Task Z_opens_the_choice_of_how_long_and_U_is_not_for_what_is_in_the_Inbox()
    {
        IRenderedComponent<InboxPage> page = ShowInbox(InboxView.All);
        await _keyboard.PressAsync(Shortcut.NextRow);

        await _keyboard.PressAsync(Shortcut.SnoozeItem);
        page.WaitForElement("#snooze-menu-1");
        await _keyboard.PressAsync(Shortcut.RestoreItem);

        Assert.Equal("Not available to you here: Move back to the Inbox.", Said);
        Assert.Empty(Server.CallsTo<IInboxService>(service => service.RestoreAsync(0, default)));
    }

    [Theory]
    [InlineData(InboxView.Archived, false)]
    [InlineData(InboxView.Snoozed, true)]
    public async Task U_moves_an_item_that_was_put_away_back(InboxView view, bool canArchive)
    {
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetArchivedAsync(default), DefaultServerAnswers.INBOX_ITEMS);
        Server.Answer<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetSnoozedAsync(default), DefaultServerAnswers.INBOX_ITEMS);
        ShowInbox(view);
        await _keyboard.PressAsync(Shortcut.NextRow);

        await _keyboard.PressAsync(Shortcut.RestoreItem);
        await _keyboard.PressAsync(Shortcut.ArchiveItem);
        await _keyboard.PressAsync(Shortcut.SnoozeItem);

        Assert.Equal([1L], Server.Sent<IInboxService, long>(service => service.RestoreAsync(0, default)));
        Assert.Equal(canArchive ? [1L] : [], Server.Sent<IInboxService, long>(service => service.ArchiveAsync(0, default)));
        Assert.Equal("Not available to you here: Snooze.", Said);
    }

    [Fact]
    public async Task In_the_Inbox_the_letters_act_on_the_task_of_the_highlighted_item()
    {
        ShowInbox(InboxView.All);
        await _keyboard.PressAsync(Shortcut.NextRow);

        await _keyboard.PressAsync(Shortcut.FollowTask);

        Assert.Equal([TASK], Server.Sent<IFollowerService, long>(service => service.FollowTaskAsync(0, default)));
    }

    [Fact]
    public void The_buttons_name_their_keys_until_the_letters_are_turned_off()
    {
        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.Equal("a", pane.Find("#task-assignee").GetAttribute("aria-keyshortcuts"));
        Assert.Equal("Shortcut: \u2068A\u2069", pane.Find("#task-assignee").GetAttribute("title"));
        Assert.Equal("\u2068Edit description\u2069 (\u2068R\u2069)", pane.Find("#edit-description").GetAttribute("title"));
        Assert.Equal("Control+Enter", pane.Find("#pane-complete").GetAttribute("aria-keyshortcuts"));

        pane.InvokeAsync(() => Services.GetRequiredService<IShortcuts>().TurnLetters(false));

        Assert.False(pane.Find("#task-assignee").HasAttribute("aria-keyshortcuts"));
        Assert.Equal("Edit description", pane.Find("#edit-description").GetAttribute("title"));
        Assert.Equal("Control+Enter", pane.Find("#pane-complete").GetAttribute("aria-keyshortcuts"));
    }

    [Fact]
    public void Every_action_on_a_task_has_one_key()
    {
        Assert.Distinct(TaskAction.ALL.Select(action => action.Shortcut));
        Assert.All(TaskAction.ALL, action => Assert.Single(ShortcutKey.Of(action.Shortcut)));
    }

    private static TaskDependencies Blocked() => TaskDependencies.None with { OpenBlockingCount = 1 };

    private void Answer(TaskDetail task) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), task);

    private IEnumerable<WorkStatus> Statuses() => Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)).Select(form => form.Status);

    private void ShowKeys() => _keys = Render<ShortcutKeys>(parameters => parameters.Add(keys => keys.Me, ME));

    /// <summary>Has the elements the page presses clicked on <paramref name="screen" />.</summary>
    private IRenderedComponent<TScreen> Clicking<TScreen>(IRenderedComponent<TScreen> screen) where TScreen : IComponent
    {
        _elements.OnPress = id =>
        {
            if (screen.FindAll($"#{id}") is not [IElement element])
                return false;

            if (!element.HasAttribute("commandfor"))
                _ = screen.InvokeAsync(() => element.Click());

            return true;
        };
        return screen;
    }

    private IRenderedComponent<TaskPane> ShowPane()
    {
        ShowKeys();
        return Clicking(WaitUntilEditable(RenderSignedIn<TaskPane>(ME, parameters => parameters.Add(pane => pane.TaskId, TASK))));
    }

    private IRenderedComponent<ProjectPage> ShowProject()
    {
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [new TaskRow(TASK, "Set up the rig", WorkStatus.ToDo, 0)])] });
        return Clicking(RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)));
    }

    /// <summary>Shows a project with its one task highlighted and no pane open.</summary>
    private async Task<IRenderedComponent<ProjectPage>> ShowRowAsync()
    {
        ShowKeys();
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _keyboard.PressAsync(Shortcut.NextRow);
        return page;
    }

    private IRenderedComponent<InboxPage> ShowInbox(InboxView view)
    {
        ShowKeys();
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo(InboxLink.PathOf(view));
        return Clicking(RenderSignedIn<InboxPage>(ME));
    }
}
