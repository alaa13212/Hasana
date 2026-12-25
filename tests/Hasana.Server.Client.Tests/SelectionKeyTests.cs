using Bunit;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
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
    [InlineData("board", "board-task-", Shortcut.MoveRowUp, null, 11L, false)]
    public async Task Ctrl_and_an_arrow_moves_all_together_beside_a_task_that_stays(string view, string prefix, Shortcut shortcut, long? section, long neighbour, bool isAfter)
    {
        await SelectAsync(view, prefix);

        await Keyboard.PressAsync(shortcut);

        SelectionMoveForm sent = Assert.Single(Server.Sent<ISelectionService, SelectionMoveForm>(service => service.MoveAsync(default!, default)));
        Assert.Equal((section, neighbour, isAfter, true), (sent.SectionId, sent.NeighbourId!.Value, sent.IsAfterNeighbour, sent.IsDropped));
        Assert.Equal([12L, 13L], sent.TaskIds);
        Assert.Empty(Server.CallsTo<ITaskHomeService>(service => service.MoveTaskAsync(default!, default)));
    }

    [Theory]
    [InlineData("list", "my-task-")]
    [InlineData("board", "my-card-")]
    public async Task My_Tasks_move_together_with_the_keys(string view, string prefix)
    {
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            new MyTasks([MyTaskLists.Group(Mine(11), Mine(12), Mine(15)), MyTaskLists.Group(Mine(13), Mine(14)) with { SectionId = LATER, Name = "Later" }]));
        ShowKeys();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{MyTasksPage.ROUTE}?view={view}");
        RenderSignedIn<MyTasksPage>(ME);
        await _mouse.ToggleAsync($"{prefix}12", $"{prefix}13");

        await Keyboard.PressAsync(Shortcut.MoveRowUp);
        await Keyboard.PressAsync(Shortcut.MoveRowDown);

        IReadOnlyList<SelectionMyTasksMoveForm> sent = Server.Sent<ISelectionService, SelectionMyTasksMoveForm>(service => service.MoveMyTasksAsync(default!, default));
        Assert.Equal([(null, 11L), (LATER, null)], sent.Select(form => (form.SectionId, form.BeforeTaskId)));
        Assert.All(sent, form => Assert.Equal([12L, 13L], form.TaskIds));

        static MyTaskRow Mine(long id) => new(Row(id), null, true);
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

    private IRenderedComponent<ProjectPage> ShowProjectPage(string view)
    {
        ShowKeys();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/projects/{DefaultServerAnswers.LAUNCH}?view={view}");
        return Clicking(RenderSignedIn<ProjectPage>(ME, parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH)));
    }
}
