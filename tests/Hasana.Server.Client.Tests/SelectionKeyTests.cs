using Bunit;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Palette;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What Shortcuts and the Command palette do while several tasks are selected.</summary>
public sealed class SelectionKeyTests : ShortcutContextBase
{
    private const long SECTION = 31;
    private const long LATER = 5;

    private readonly StubBrowserSelecting _mouse = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private IRenderedComponent<CommandPalette> _palette = null!;

    private List<string> Headings => _palette.FindAll("#command-palette [role=group] > .palette-heading").Select(heading => heading.TextContent.Trim()).ToList();

    private List<string> Actions => _palette.FindAll("[id^=palette-act-] .palette-name").Select(name => name.TextContent.Trim()).ToList();

    public SelectionKeyTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IBrowserClipboard>(new StubBrowserClipboard());
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), DefaultServerAnswers.LAUNCH_DETAIL with
        {
            CanEdit = true,
            Sections = [new SectionView(null, null, [Row(11), Row(12), Row(15)]), new SectionView(SECTION, "Polish", [Row(13), Row(14)])],
        });
        AnswerStanding(Standing());
    }

    [Theory]
    [InlineData(0, WorkStatus.Done)]
    [InlineData(1, WorkStatus.Done)]
    [InlineData(2, WorkStatus.ToDo)]
    public async Task Ctrl_and_Enter_completes_all_and_goes_back_only_when_every_one_is_completed(int completed, WorkStatus expected)
    {
        AnswerStanding(Standing() with { CompletedCount = completed });
        await SelectAsync();

        await Keyboard.PressAsync(Shortcut.CompleteTask);

        SelectionStatusForm sent = Assert.Single(Server.Sent<ISelectionService, SelectionStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal(expected, sent.Status);
        Assert.Equal([12L, 13L], sent.TaskIds);
        Assert.Empty(Statuses());
    }

    [Theory]
    [InlineData(Shortcut.AssignTask, "selection-assign", "#selection-assign-options")]
    [InlineData(Shortcut.SetTaskDates, "selection-due-date", "[data-date]")]
    [InlineData(Shortcut.TagTask, "selection-tags-button", ".menu-heading")]
    public async Task A_D_and_T_open_the_pickers_of_the_bar(Shortcut shortcut, string pressed, string opened)
    {
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        await Keyboard.PressAsync(shortcut);

        Assert.Equal([pressed], Elements.Pressed);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll(opened)));
    }

    [Theory]
    [InlineData(Shortcut.AddToProject, "selection-form-project")]
    [InlineData(Shortcut.HandOffTask, "selection-form-handoff")]
    public async Task P_and_H_ask_once_for_all(Shortcut shortcut, string dialog)
    {
        await SelectAsync();

        await Keyboard.PressAsync(shortcut);

        Assert.Equal([dialog], Elements.OpenedDialogs.Select(id => id.ToLowerInvariant()));
    }

    [Theory]
    [InlineData("en", "You now follow every selected task.", "You no longer follow the selected tasks.")]
    [InlineData("ar", "أنت تتابع كل المهام المحددة الآن.", "لم تعد تتابع المهام المحددة.")]
    public async Task F_follows_all_and_stops_only_when_every_one_is_followed(string code, string followed, string stopped)
    {
        UseLanguage(code);
        AnswerStanding(Standing() with { FollowedCount = 1 });
        await SelectAsync();
        await Keyboard.PressAsync(Shortcut.FollowTask);
        Assert.Equal([12L, 13L], Assert.Single(Server.Sent<ISelectionService, IReadOnlyList<long>>(service => service.FollowAsync(default!, default))));
        Assert.Equal(followed, Said);

        AnswerStanding(Standing() with { FollowedCount = 2 });
        await Keyboard.PressAsync(Shortcut.FollowTask);

        Assert.Equal([12L, 13L], Assert.Single(Server.Sent<ISelectionService, IReadOnlyList<long>>(service => service.StopFollowingAsync(default!, default))));
        Assert.Equal(stopped, Said);
    }

    [Fact]
    public async Task M_claims_what_can_be_claimed_and_assigns_the_rest_to_the_person()
    {
        await SelectAsync();
        await Keyboard.PressAsync(Shortcut.AssignToMe);
        Assert.Single(Server.CallsTo<ISelectionService>(service => service.ClaimAsync(default!, default)));

        AnswerStanding(Standing() with { Blocked = [Blocking(SelectionAction.Claim)] });
        await Keyboard.PressAsync(Shortcut.AssignToMe);

        SelectionAssignmentForm sent = Assert.Single(Server.Sent<ISelectionService, SelectionAssignmentForm>(service => service.AssignAsync(default!, default)));
        Assert.Equal((ME.Id, null), (sent.PersonId, sent.TeamId));
        Assert.Equal([12L, 13L], sent.TaskIds);
    }

    [Theory]
    [InlineData("en", 1, "1 task is now assigned to you.")]
    [InlineData("en", 2, "2 tasks are now assigned to you.")]
    [InlineData("en", 11, "11 tasks are now assigned to you.")]
    [InlineData("ar", 1, "مهمة واحدة مُسنَدة إليك الآن.")]
    [InlineData("ar", 2, "مهمتان مُسنَدتان إليك الآن.")]
    [InlineData("ar", 3, "3 مهام مُسنَدة إليك الآن.")]
    [InlineData("ar", 11, "11 مهمة مُسنَدة إليك الآن.")]
    public async Task Claiming_says_how_many_tasks_are_the_persons_and_offers_no_Undo(string code, int count, string words)
    {
        UseLanguage(code);
        List<long> ids = Enumerable.Range(1, count).Select(id => (long)id).ToList();
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, ids.Select(Row).ToList())] });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<ProjectPage> page = ShowProjectPage("list");
        await _mouse.ToggleAsync(ids.Select(id => $"task-{id}").ToArray());

        await page.Find("#selection-more-button").ClickAsync();
        await page.Find("#selection-claim").ClickAsync();

        Assert.Equal(ids, Assert.Single(Server.Sent<ISelectionService, SelectionClaimForm>(service => service.ClaimAsync(default!, default))).TaskIds);
        Assert.Equal(words, Said);
        Assert.Empty(message.FindAll("#undo-button"));
    }

    [Fact]
    public async Task Claiming_that_a_task_refuses_names_the_task_and_says_nothing_else()
    {
        Server.Fault<ISelectionService>(service => service.ClaimAsync(default!, default), new SelectionRefusedException([new BlockingTask(12, "Task 12", Refusal.NotInIntake)]));
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        await Keyboard.PressAsync(Shortcut.AssignToMe);

        Assert.Equal([SelectionBlockers.ID], Elements.OpenedDialogs);
        Assert.Contains("Task 12", page.Find($"#{SelectionBlockers.ID}").TextContent, StringComparison.Ordinal);
        Assert.Empty(Said);
    }

    [Theory]
    [InlineData("en", Shortcut.AssignTask, SelectionAction.Assign)]
    [InlineData("ar", Shortcut.SetTaskDates, SelectionAction.ChangeDates)]
    [InlineData("en", Shortcut.HandOffTask, SelectionAction.HandOff)]
    [InlineData("ar", Shortcut.FollowTask, SelectionAction.Follow)]
    public async Task A_key_that_some_task_refuses_names_it_and_changes_nothing(string code, Shortcut shortcut, SelectionAction action)
    {
        UseLanguage(code);
        AnswerStanding(Standing() with { Blocked = [Blocking(action)] });
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        await Keyboard.PressAsync(shortcut);

        Assert.Equal(["selection-blocked"], Elements.OpenedDialogs);
        Assert.Contains("Task 12", page.Find("#selection-blocking").TextContent, StringComparison.Ordinal);
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.FollowAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "one task at a time")]
    [InlineData("ar", "مهمة واحدة في كل مرة")]
    public async Task Keys_for_one_task_say_so_and_change_nothing(string code, string words)
    {
        UseLanguage(code);
        await SelectAsync();

        foreach (Shortcut shortcut in new[] { Shortcut.DescribeTask, Shortcut.CommentOnTask, Shortcut.AddSubtask, Shortcut.AddSubtaskSection, Shortcut.LikeTask })
        {
            await Keyboard.PressAsync(shortcut);
            Assert.Contains(words, Said, StringComparison.Ordinal);
        }

        Assert.Empty(Elements.Pressed);
        Assert.Equal(["task-12", "task-13"], _mouse.SelectedIds);
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)));
    }

    [Theory]
    [InlineData("list", "task-", Shortcut.MoveRowUp, null, 11L, false)]
    [InlineData("list", "task-", Shortcut.MoveRowDown, SECTION, 14L, true)]
    public async Task Ctrl_and_an_arrow_moves_all_together_beside_a_task_that_stays(string view, string prefix, Shortcut shortcut, long? section, long neighbour, bool isAfter)
    {
        await SelectAsync(view, prefix);

        await Keyboard.PressAsync(shortcut);

        SelectionMoveForm sent = Assert.Single(Server.Sent<ISelectionService, SelectionMoveForm>(service => service.MoveAsync(default!, default)));
        Assert.Equal((section, neighbour, isAfter, true), (sent.SectionId, sent.NeighbourId!.Value, sent.IsAfterNeighbour, sent.IsDropped));
        Assert.Equal([12L, 13L], sent.TaskIds);
        Assert.Empty(Server.CallsTo<ITaskHomeService>(service => service.MoveTaskAsync(default!, default)));
    }

    [Fact]
    public async Task On_a_board_the_cards_of_each_column_move_within_it()
    {
        await SelectAsync("board", "board-task-");
        await Keyboard.PressAsync(Shortcut.MoveRowUp);
        Assert.Equal([(null, 11L, "12")], Moves());

        await Keyboard.PressAsync(Shortcut.MoveRowDown);

        Assert.Equal([(null, 11L, "12"), (null, 15L, "12"), (SECTION, 14L, "13")], Moves());

        IEnumerable<(long?, long, string)> Moves() =>
            Server.Sent<ISelectionService, SelectionMoveForm>(service => service.MoveAsync(default!, default)).Select(form => (form.SectionId, form.NeighbourId!.Value, string.Join(' ', form.TaskIds)));
    }

    [Theory]
    [InlineData("list", "task-")]
    [InlineData("board", "board-task-")]
    public async Task Tasks_of_several_groups_of_a_section_move_within_their_groups(string view, string prefix)
    {
        PersonSummary huda = new(1, "Huda", "huda@alnoor.example");
        PersonSummary mona = new(2, "Mona", "mona@alnoor.example");
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), DefaultServerAnswers.LAUNCH_DETAIL with
        {
            CanEdit = true,
            Sections = [new SectionView(null, null, [Row(11) with { Assignee = huda }, Row(12) with { Assignee = huda }, Row(14) with { Assignee = mona }, Row(13) with { Assignee = mona }])],
        });
        await SelectAsync($"{view}&by=Assignee", prefix);

        await Keyboard.PressAsync(Shortcut.MoveRowUp);

        Assert.Equal([(11L, "12"), (14L, "13")],
            Server.Sent<ISelectionService, SelectionMoveForm>(service => service.MoveAsync(default!, default)).Select(form => (form.NeighbourId!.Value, string.Join(' ', form.TaskIds))));
    }

    [Fact]
    public async Task My_Tasks_move_together_with_the_keys()
    {
        await SelectMineAsync("list", "my-task-");

        await Keyboard.PressAsync(Shortcut.MoveRowUp);
        await Keyboard.PressAsync(Shortcut.MoveRowDown);

        Assert.Equal([(null, 11L, "12 13"), (LATER, null, "12 13")], MyMoves());
    }

    [Fact]
    public async Task On_the_board_of_My_Tasks_the_cards_of_each_column_move_within_it()
    {
        await SelectMineAsync("board", "my-card-");

        await Keyboard.PressAsync(Shortcut.MoveRowUp);
        await Keyboard.PressAsync(Shortcut.MoveRowDown);

        Assert.Equal([(null, 11L, "12"), (null, null, "12"), (LATER, null, "13")], MyMoves());
    }

    [Theory]
    [InlineData("en", "Mark not started", "Mark in progress")]
    [InlineData("ar", "تحديد كغير مبدوءة", "تحديد كقيد التنفيذ")]
    public async Task While_every_selected_task_is_completed_the_bar_and_the_palette_offer_no_completing(string code, string notStarted, string inProgress)
    {
        UseLanguage(code);
        AnswerStanding(Standing() with { CompletedCount = 2 });
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        Assert.Equal(notStarted, page.Find("#selection-complete").TextContent.Trim());
        await page.Find("#selection-more-button").ClickAsync();
        Assert.Empty(page.FindAll("#selection-settodo"));

        await _palette.InvokeAsync(_palette.Instance.OpenAsync);
        Assert.Equal([inProgress, notStarted], Actions.Take(2));
        await page.Find("#selection-complete").ClickAsync();

        Assert.Equal(WorkStatus.ToDo, Assert.Single(Server.Sent<ISelectionService, SelectionStatusForm>(service => service.SetStatusAsync(default!, default))).Status);
    }

    [Theory]
    [InlineData("#selection-tags-button", "T")]
    [InlineData("#selection-copy", "C")]
    public async Task The_buttons_of_the_bar_name_their_keys(string button, string key)
    {
        IRenderedComponent<ProjectPage> page = await SelectAsync();

        Assert.Contains(key, page.Find(button).GetAttribute("aria-keyshortcuts"), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Ctrl_and_Enter_in_a_field_of_the_pane_completes_the_open_task_alone(bool isInPaneField)
    {
        Answer(MINE_TO_CHANGE);
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        await page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, TASK)));
        page.WaitForElement("#task-pane #task-name");

        await Keyboard.PressAsync(Shortcut.CompleteTask, isInPaneField);

        Assert.Equal(isInPaneField ? [WorkStatus.Done] : [], Statuses());
        Assert.Equal(isInPaneField ? 0 : 1, Server.CallsTo<ISelectionService>(service => service.SetStatusAsync(default!, default)).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Keys_for_one_task_work_on_the_only_one_left_selected(bool isAnotherOpen)
    {
        Answer(MINE_TO_CHANGE);
        IRenderedComponent<ProjectPage> page = await SelectAsync();
        if (isAnotherOpen)
        {
            await page.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.TaskPathOf(DefaultServerAnswers.LAUNCH, 14)));
            page.WaitForElement("#task-pane #task-name");
        }

        await _mouse.ToggleAsync("task-13");
        Assert.Equal(["task-12"], _mouse.SelectedIds);
        await Keyboard.PressAsync(Shortcut.AddSubtaskSection);

        Assert.Empty(Said);
        page.WaitForAssertion(() => Assert.Contains("task-row-open", page.Find("#task-12").ClassList));
    }

    [Theory]
    [InlineData("en", "2 tasks selected", "Mark complete", "Hand off")]
    [InlineData("ar", "مهمتان محددتان", "تحديد كمكتملة", "تسليم")]
    public async Task The_palette_starts_with_what_every_selected_task_allows(string code, string heading, string complete, string handOff)
    {
        UseLanguage(code);
        AnswerStanding(Standing() with { Blocked = [Blocking(SelectionAction.HandOff), Blocking(SelectionAction.Delete)] });
        await SelectAsync();

        await _palette.InvokeAsync(_palette.Instance.OpenAsync);

        Assert.Equal(heading, Headings[0]);
        Assert.Equal(complete, Actions[0]);
        Assert.DoesNotContain(Actions, name => name.StartsWith(handOff, StringComparison.Ordinal));
        AssertFitsAPhone(_palette);

        await _palette.Find("#palette-text").KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal([12L, 13L], Assert.Single(Server.Sent<ISelectionService, SelectionStatusForm>(service => service.SetStatusAsync(default!, default))).TaskIds);
    }

    [Fact]
    public async Task One_selected_task_that_is_highlighted_keeps_the_keys_of_one_task()
    {
        Answer(MINE_TO_CHANGE);
        ShowProjectPage("list");
        await Keyboard.PressAsync(Shortcut.NextRow);
        await _mouse.ToggleAsync("task-11");

        await Keyboard.PressAsync(Shortcut.LikeTask);

        Assert.DoesNotContain("one task at a time", Said, StringComparison.Ordinal);
    }

    private static TaskRow Row(long id) => new(id, $"Task {id}", WorkStatus.ToDo, 0);

    private static SelectedTaskLink LinkOf(long id) => new(id, $"Task {id}", $"/projects/1?task={id}") { ProjectId = DefaultServerAnswers.LAUNCH };

    private static SelectionStanding Standing() => new([], [], 0) { Links = [LinkOf(12), LinkOf(13)] };

    private static BlockedAction Blocking(SelectionAction action) => new(action, [new BlockingTask(12, "Task 12", Refusal.ProjectChangeNotAllowed)]);

    private void AnswerStanding(SelectionStanding standing) => Server.Answer<ISelectionService, SelectionStanding>(service => service.GetStandingAsync(default!, default), standing);

    private protected override void ShowKeys()
    {
        base.ShowKeys();
        _palette = Render<CommandPalette>(parameters => parameters.Add(palette => palette.Me, ME));
    }

    /// <summary>Shows the project and selects 12 and 13.</summary>
    private async Task<IRenderedComponent<ProjectPage>> SelectAsync(string view = "list", string prefix = "task-")
    {
        IRenderedComponent<ProjectPage> page = ShowProjectPage(view);
        await _mouse.ToggleAsync($"{prefix}12", $"{prefix}13");
        return page;
    }

    /// <summary>Shows My Tasks, of 11, 12 and 15 above 13 and 14 in Later, and selects 12 and 13.</summary>
    private Task SelectMineAsync(string view, string prefix)
    {
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            new MyTasks([MyTaskLists.Group(Mine(11), Mine(12), Mine(15)), MyTaskLists.Group(Mine(13), Mine(14)) with { SectionId = LATER, Name = "Later" }]));
        ShowKeys();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{MyTasksPage.ROUTE}?view={view}");
        RenderSignedIn<MyTasksPage>(ME);
        return _mouse.ToggleAsync($"{prefix}12", $"{prefix}13");

        static MyTaskRow Mine(long id) => new(Row(id), null, true);
    }

    private IEnumerable<(long?, long?, string)> MyMoves() =>
        Server.Sent<ISelectionService, SelectionMyTasksMoveForm>(service => service.MoveMyTasksAsync(default!, default)).Select(form => (form.SectionId, form.BeforeTaskId, string.Join(' ', form.TaskIds)));

    private IRenderedComponent<ProjectPage> ShowProjectPage(string view)
    {
        ShowKeys();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/projects/{DefaultServerAnswers.LAUNCH}?view={view}");
        return Clicking(RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)));
    }
}
