using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Deletion;
using Hasana.Application.Likes;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Application.Projects;
using Hasana.Server.Client.Selecting;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The menu that a right click on the row of a task opens.</summary>
public sealed class RowMenuTests : ShortcutContextBase
{
    private const string ROW = "task-21";
    private const string OTHER_ROW = "task-99";

    private readonly StubBrowserSelecting _mouse = new();

    public RowMenuTests()
    {
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Answer(MINE_TO_CHANGE with { CanDelete = true });
    }

    [Theory]
    [InlineData("en", "Mark complete", "Delete task")]
    [InlineData("ar", "تحديد كمكتملة", "حذف المهمة")]
    public async Task A_right_click_highlights_the_row_and_lists_what_the_person_may_do(string code, string first, string last)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowPage();

        await AskAsync(page);

        Assert.Equal(ROW, Keyboard.Highlighted);
        Assert.Equal("--pointer-left: 120.5px; --pointer-top: 80px", page.Find(".row-menu").GetAttribute("style"));
        Assert.Contains(RowMenu.ID, Elements.Focused);
        IReadOnlyList<string> names = page.FindAll($"#{RowMenu.ID} > .btn").Select(NameOf).ToList();
        Assert.Equal((first, last), (names[0], names[^1]));
        IElement tab = page.Find("#row-menu-act-OpenInNewTab");
        Assert.Equal(("_blank", ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, TASK)), (tab.GetAttribute("target"), tab.GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task What_the_task_allows_is_awaited_in_the_open_menu()
    {
        TaskCompletionSource<TaskDetail> reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        IRenderedComponent<ProjectPage> page = ShowPage();

        _ = AskAsync(page);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        IReadOnlyList<string> told = KeysOf(page);
        Assert.Equal(["act-MarkComplete", "act-MarkInProgress", "act-ShortcutCommentOnTask", "act-ShortcutAddSubtask", "act-ShortcutTagTask", "act-Like", "act-RequestApproval", "act-CopyTaskLink", "act-OpenInNewTab"], told);
        reading.SetResult(READ_ONLY);
        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        Assert.Empty(page.FindAll("#row-menu-act-DeleteTask"));
        Assert.NotEmpty(page.FindAll("#row-menu-act-CopyTaskLink"));
    }

    [Fact]
    public async Task A_status_picked_shows_before_the_server_answers_and_returns_when_it_is_refused()
    {
        TaskCompletionSource<object?> saving = Server.Hold<ITaskService>(service => service.SetStatusAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowPage();
        Assert.Empty(page.FindAll($"#{ROW} .task-done"));
        await AskAsync(page);

        _ = page.InvokeAsync(() => page.Find("#row-menu-act-MarkComplete").Click());

        page.WaitForAssertion(() => Assert.Equal(nameof(WorkStatus.Done), StatusOf(page)));
        Assert.Empty(page.FindAll(".row-menu"));

        saving.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));

        page.WaitForAssertion(() => Assert.Equal(nameof(WorkStatus.ToDo), StatusOf(page)));
        Assert.NotEmpty(Said);
    }

    [Fact]
    public async Task A_row_that_tells_everything_opens_its_whole_menu_and_reads_nothing()
    {
        TellRights(TaskActs.Change | TaskActs.TakeOn | TaskActs.HandOff | TaskActs.StopFollowing | TaskActs.AddToProject | TaskActs.MarkMilestone | TaskActs.Duplicate | TaskActs.SaveAsTemplate | TaskActs.Delete);
        IRenderedComponent<ProjectPage> page = ShowPage();
        int reads = Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)).Count;

        await AskAsync(page);

        Assert.Empty(page.FindAll($"#{RowMenu.ID} .placeholder-row"));
        Assert.Equal(["act-MarkComplete", "act-MarkInProgress", "act-ShortcutAssignTask", "act-AssignToMe", "act-ShortcutSetTaskDates", "act-ShortcutCommentOnTask", "act-ShortcutAddSubtask", "act-ShortcutTagTask", "act-ShortcutAddToProject",
            "act-Like", "act-Unfollow", "act-RequestApproval", "act-MarkMilestone", "act-CopyTaskLink", "act-OpenInNewTab", "act-DuplicateTask", "act-SaveAsTemplate", "act-DeleteTask"], KeysOf(page));
        Assert.Equal(["row-menu-act-ShortcutCommentOnTask", "row-menu-act-Like", "row-menu-act-CopyTaskLink"], page.FindAll($"#{RowMenu.ID} > .menu-group").Select(entry => entry.Id));
        Assert.Equal(reads, Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)).Count);
    }

    [Fact]
    public async Task A_card_of_the_board_tells_everything_as_a_row_does()
    {
        TellRights(TaskActs.Change | TaskActs.Duplicate | TaskActs.Delete);
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = ShowPage();
        int reads = Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)).Count;

        await page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace($"board-{ROW}", 0, 0)));

        Assert.Empty(page.FindAll($"#{RowMenu.ID} .placeholder-row"));
        Assert.Contains("act-DuplicateTask", KeysOf(page));
        Assert.Contains("act-DeleteTask", KeysOf(page));
        Assert.Equal(reads, Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)).Count);
    }

    [Fact]
    public async Task A_row_tells_only_what_the_person_may_do()
    {
        TellRights(TaskActs.Follow);
        IRenderedComponent<ProjectPage> page = ShowPage();

        await AskAsync(page);

        Assert.Equal(["act-ShortcutAssignTask", "act-ShortcutSetTaskDates", "act-ShortcutCommentOnTask", "act-Like", "act-Follow", "act-CopyTaskLink", "act-OpenInNewTab"], KeysOf(page));
    }

    [Theory]
    [InlineData("act-ShortcutAssignTask", "assignee-of-21")]
    [InlineData("act-ShortcutSetTaskDates", "due-of-21")]
    public async Task Picking_the_assignee_or_dates_opens_the_picker_in_the_row(string entry, string picker)
    {
        TellRights(TaskActs.Change);
        Elements.OnPage.Add(picker);
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);

        await page.InvokeAsync(() => page.Find($"#row-menu-{entry}").Click());

        Assert.Contains(picker, Elements.Pressed);
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Fact]
    public async Task What_the_row_tells_keeps_its_place_once_the_task_is_read()
    {
        TaskCompletionSource<TaskDetail> reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        IRenderedComponent<ProjectPage> page = ShowPage();
        _ = AskAsync(page);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        IReadOnlyList<string> told = KeysOf(page);

        reading.SetResult(MINE_TO_CHANGE with { Status = WorkStatus.ToDo, CanDelete = true });

        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        IReadOnlyList<string> all = KeysOf(page);
        Assert.Equal(told, all.Take(told.Count));
        Assert.Equal("act-DeleteTask", all[^1]);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_menu_of_a_request_names_it_and_lists_what_every_task_allows_while_it_is_read(string code)
    {
        UseLanguage(code);
        TaskCompletionSource<TaskDetail> reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        ShowKeys();
        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(shown => shown.TeamId, 1));

        _ = page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace("intake-task-21", 120.5, 80)));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        Assert.Equal(page.Find("#intake-task-21 .row-link").TextContent.Trim(), page.Find($"#{RowMenu.ID} .sheet-menu-name").TextContent.Trim());
        IReadOnlyList<string> told = KeysOf(page);
        Assert.Contains("act-ShortcutCommentOnTask", told);
        Assert.Contains("act-CopyTaskLink", told);

        reading.SetResult(MINE_TO_CHANGE);

        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#{RowMenu.ID} .placeholder-row")));
        Assert.Equal(told, KeysOf(page).Take(told.Count));
    }

    [Theory]
    [InlineData(WorkStatus.ToDo, true)]
    [InlineData(WorkStatus.InReview, false)]
    public async Task A_task_under_review_is_not_told_to_be_completed(WorkStatus status, bool isReviewed)
    {
        Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        ShowKeys();
        IRenderedComponent<ProjectPage> page = ShowProject(row => row with { Status = status, IsReviewed = isReviewed });

        _ = AskAsync(page);

        page.WaitForAssertion(() => Assert.Contains("act-ShortcutCommentOnTask", KeysOf(page)));
        Assert.DoesNotContain("act-MarkComplete", KeysOf(page));
        Assert.Equal(!isReviewed, KeysOf(page).Contains("act-RequestApproval"));
    }

    [Fact]
    public async Task Undo_is_offered_while_the_task_is_read_again_and_withdrawn_when_it_no_longer_allows_the_change()
    {
        TaskCompletionSource<TaskDetail> reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowPage();
        _ = AskAsync(page);
        page.WaitForAssertion(() => Assert.Contains("act-MarkComplete", KeysOf(page)));

        _ = page.InvokeAsync(() => page.Find("#row-menu-act-MarkComplete").Click());

        message.WaitForElement("#undo-button");
        Assert.Equal(nameof(WorkStatus.Done), StatusOf(page));
        Assert.Empty(Statuses());

        reading.SetResult(READ_ONLY);

        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
        page.WaitForAssertion(() => Assert.Equal(nameof(WorkStatus.ToDo), StatusOf(page)));
        Assert.Empty(Statuses());
        Assert.NotEmpty(Said);
    }

    [Fact]
    public async Task A_task_is_marked_a_Milestone_at_once_unless_that_takes_dates_from_it_which_the_pane_asks_about()
    {
        TellRights(TaskActs.Change | TaskActs.MarkMilestone);
        Server.Answer<ITaskService>(service => service.SetMilestoneAsync(default!, default));
        Answer(MINE_TO_CHANGE with { CanMarkMilestone = true });
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);
        await page.Find("#row-menu-act-MarkMilestone").ClickAsync();
        Assert.True(Assert.Single(Server.Sent<ITaskService, MilestoneForm>(service => service.SetMilestoneAsync(default!, default))).IsMilestone);

        Answer(MINE_TO_CHANGE with { CanMarkMilestone = true, DueDate = new DateOnly(2026, 12, 25), StartDate = new DateOnly(2026, 12, 20) });
        await AskAsync(page);
        await page.Find("#row-menu-act-MarkMilestone").ClickAsync();

        Assert.Single(Server.CallsTo<ITaskService>(service => service.SetMilestoneAsync(default!, default)));
        page.WaitForAssertion(() => Assert.Equal(["mark-milestone-dialog"], Elements.OpenedDialogs));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_row_says_its_task_is_a_Milestone_only_once_the_task_read_again_allows_it(bool isDatedSince)
    {
        TellRights(TaskActs.Change | TaskActs.MarkMilestone);
        Server.Answer<ITaskService>(service => service.SetMilestoneAsync(default!, default));
        TaskCompletionSource<TaskDetail> reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);

        _ = page.InvokeAsync(() => page.Find("#row-menu-act-MarkMilestone").Click());
        Assert.Empty(Said);
        reading.SetResult(MINE_TO_CHANGE with { CanMarkMilestone = true, DueDate = new DateOnly(2026, 12, 25), StartDate = isDatedSince ? new DateOnly(2026, 12, 20) : null });

        if (isDatedSince)
            page.WaitForAssertion(() => Assert.Single(page.FindAll("#mark-milestone-dialog")));
        else
            page.WaitForAssertion(() => Assert.Contains("is now a milestone", Said, StringComparison.Ordinal));

        Assert.Equal(isDatedSince, Said.Length == 0);
        Assert.Equal(isDatedSince ? 0 : 1, Server.CallsTo<ITaskService>(service => service.SetMilestoneAsync(default!, default)).Count);
    }

    [Fact]
    public async Task A_like_picked_shows_before_the_server_answers()
    {
        Server.Hold<ILikeService>(service => service.SetLikeAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);

        _ = page.InvokeAsync(() => page.Find("#row-menu-act-Like").Click());

        page.WaitForAssertion(() => Assert.Contains("1", page.Find($"#{ROW} .like").TextContent, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_task_duplicated_shows_its_copy_after_it_before_the_server_answers_and_Undo_deletes_the_copy()
    {
        Answer(MINE_TO_CHANGE with { CanDuplicate = true });
        TaskCompletionSource<long> copying = Server.Hold<ITaskCopyService, long>(service => service.DuplicateAsync(default!, default));
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);
        IReadOnlyList<string> before = NamesOf(page);

        _ = page.InvokeAsync(() => page.Find("#row-menu-act-DuplicateTask").Click());

        page.WaitForAssertion(() => Assert.Equal(before.Count + 1, NamesOf(page).Count));
        int place = page.FindAll(".task-item").ToList().FindIndex(row => row.QuerySelector($"#check-{TASK}") is not null);
        string copy = NamesOf(page)[place + 1];
        Assert.EndsWith("(copy)", copy, StringComparison.Ordinal);
        Task pressing = message.WaitForElement("#undo-button").ClickAsync();
        page.WaitForAssertion(() => Assert.Equal(before, NamesOf(page)));
        Assert.Empty(Server.Sent<IDeletionService, long>(service => service.DeleteTaskAsync(0, default)));

        copying.SetResult(98);
        await pressing;

        DuplicateTaskForm sent = Assert.Single(Server.Sent<ITaskCopyService, DuplicateTaskForm>(service => service.DuplicateAsync(default!, default)));
        Assert.Equal((TASK, copy), (sent.TaskId, sent.Name));
        message.WaitForAssertion(() => Assert.Equal([98L], Server.Sent<IDeletionService, long>(service => service.DeleteTaskAsync(0, default))));
    }

    [Fact]
    public async Task A_refused_copy_leaves_the_list_and_only_who_may_is_offered_one()
    {
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);
        Assert.DoesNotContain("act-DuplicateTask", KeysOf(page));
        await page.Find("[data-menu-backdrop]").ClickAsync();
        Answer(MINE_TO_CHANGE with { CanDuplicate = true });
        Server.Refuse<ITaskCopyService>(service => service.DuplicateAsync(default!, default), Refusal.TooManySubtasksToDuplicate);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        await AskAsync(page);
        IReadOnlyList<string> before = NamesOf(page);

        await page.InvokeAsync(() => page.Find("#row-menu-act-DuplicateTask").Click());

        page.WaitForAssertion(() => Assert.Contains("too many subtasks", Said, StringComparison.Ordinal));
        Assert.Equal(before, NamesOf(page));
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Escape_and_a_click_beside_the_menu_close_it_and_return_to_the_row(bool isByKey)
    {
        IRenderedComponent<ProjectPage> page = ShowPage();
        await AskAsync(page);

        if (isByKey)
            await page.Find($"#{RowMenu.ID}").KeyDownAsync("Escape");
        else
            await page.Find("[data-menu-backdrop]").ClickAsync();

        Assert.Empty(page.FindAll(".row-menu"));
        Assert.Equal(ROW, Keyboard.Highlighted);
    }

    [Fact]
    public async Task A_row_that_has_left_the_page_opens_no_menu()
    {
        IRenderedComponent<ProjectPage> page = ShowPage();

        await page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace(OTHER_ROW, 0, 0)));

        Assert.Empty(page.FindAll(".row-menu"));
    }

    private static IReadOnlyList<string> KeysOf(IRenderedComponent<IComponent> page) => page.FindAll($"#{RowMenu.ID} > .btn").Select(line => line.Id!["row-menu-".Length..]).ToList();

    private static string NameOf(IElement line) => line.QuerySelector("span:not(.palette-keys)")?.TextContent ?? line.TextContent.Trim();

    private static IReadOnlyList<string> NamesOf(IRenderedComponent<ProjectPage> page) => page.FindAll(".task-item .task-name").Select(name => name.TextContent.Trim()).ToList();

    private static string? StatusOf(IRenderedComponent<ProjectPage> page) => page.Find($"#check-{TASK}").GetAttribute("data-status");

    /// <summary>Has the rows tell that the person may assign the task, change its dates and do <paramref name="acts" />.</summary>
    private void TellRights(TaskActs acts) => Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(service => service.GetRowRightsAsync(default!, default),
        [new TaskRowRights(TASK, true, new TaskDateRights(TASK, true, true, "Design"), acts)]);

    private IRenderedComponent<ProjectPage> ShowPage()
    {
        ShowKeys();
        return ShowProject();
    }

    private Task AskAsync(IRenderedComponent<ProjectPage> page) => page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace(ROW, 120.5, 80)));
}
