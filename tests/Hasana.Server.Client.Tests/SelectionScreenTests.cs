using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Selecting;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SelectionScreenTests : LocalisedContextBase
{
    private const long SECTION = 31;

    /// <summary>A project of 11 and 12 in no section, and 13 and 14 in Polish.</summary>
    private static readonly ProjectDetail LAUNCH = ProjectOf([11, 12], [13, 14]);

    private readonly StubBrowserShortcuts _keyboard = new();
    private readonly StubBrowserSelecting _mouse = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserClipboard _clipboard = new();
    private readonly StubChangeFeed _feed = new();
    private IRenderedComponent<ShortcutKeys> _keys = null!;

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public SelectionScreenTests()
    {
        Services.AddSingleton<IBrowserShortcuts>(_keyboard);
        Services.AddSingleton<IBrowserSelecting>(_mouse);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserClipboard>(_clipboard);
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<IChangeFeed>(_feed);
        AnswerProject(LAUNCH);
    }

    [Theory]
    [InlineData("en", "1 task selected", "2 tasks selected", "3 tasks selected")]
    [InlineData("ar", "مهمة واحدة محددة", "مهمتان محددتان", "3 مهام محددة")]
    public async Task Ctrl_and_click_adds_and_removes_a_task_and_the_count_is_told(string code, string one, string two, string three)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();
        Assert.Equal(string.Empty, Count(page));
        Assert.Empty(page.FindAll("#selection-bar"));

        await _mouse.ToggleAsync("task-11");
        Assert.Equal(one, Count(page));
        await _mouse.ToggleAsync("task-14", "task-12");
        Assert.Equal(three, Count(page));
        Assert.Equal(["task-11", "task-12", "task-14"], _mouse.SelectedIds);

        await _mouse.ToggleAsync("task-14");
        Assert.Equal(two, Count(page));
        AssertFitsAPhone(page);

        await page.Find("#selection-clear").ClickAsync();

        Assert.Empty(_mouse.SelectedIds);
        Assert.Empty(page.FindAll("#selection-bar"));
        Assert.Null(_keyboard.Highlighted);
    }

    [Fact]
    public async Task A_right_click_on_a_selected_task_acts_on_all_and_one_beside_them_ends_the_Selection()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-12");

        await page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace("task-12", 0, 0)));

        Assert.Equal("2 tasks selected", page.Find("#row-menu > .menu-heading").TextContent);
        Assert.Equal(["task-11", "task-12"], _mouse.SelectedIds);

        await page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace("task-14", 0, 0)));

        Assert.Empty(_mouse.SelectedIds);
        Assert.Equal("task-14", _keyboard.Highlighted);
    }

    [Fact]
    public async Task The_menu_of_selected_tasks_lists_the_main_actions_before_their_standing_is_read_and_keeps_them_in_place()
    {
        TaskCompletionSource<SelectionStanding> reading = Server.Hold<ISelectionService, SelectionStanding>(service => service.GetStandingAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-12");

        _ = page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace("task-12", 0, 0)));

        page.WaitForAssertion(() => Assert.Equal(["Mark complete", "Mark in progress", "Pick the assignee", "Assign to me", "Set the dates"], NamesInMenu()));
        IReadOnlyList<string> atOnce = NamesInMenu();
        reading.SetResult(Named("Task 11") with { Blocked = [new BlockedAction(SelectionAction.Claim, [new BlockingTask(11, "Task 11", Refusal.ClaimNotAllowed)])] });
        page.WaitForAssertion(() => Assert.Contains("Copy names and links", NamesInMenu()));
        Assert.Equal(atOnce, NamesInMenu().Take(atOnce.Count));

        IReadOnlyList<string> NamesInMenu() => page.FindAll("#row-menu > .btn span:not(.palette-keys)").Select(name => name.TextContent.Trim()).ToList();
    }

    [Fact]
    public async Task The_menu_of_selected_tasks_leaves_out_at_once_what_a_row_tells_is_not_allowed()
    {
        Server.Answer<ITaskService, IReadOnlyList<TaskRowRights>>(
            service => service.GetRowRightsAsync(default!, default),
            [
                new TaskRowRights(11, true, new TaskDateRights(11, true, true, "Design")),
                new TaskRowRights(12, true, new TaskDateRights(12, false, false, "Design")),
            ]);
        Server.Hold<ISelectionService, SelectionStanding>(service => service.GetStandingAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-12");

        _ = page.InvokeAsync(() => _mouse.AskMenuAsync(new RowMenuPlace("task-12", 0, 0)));

        page.WaitForAssertion(() => Assert.Contains("Pick the assignee", page.Find("#row-menu").TextContent));
        Assert.DoesNotContain("Set the dates", page.Find("#row-menu").TextContent);
    }

    [Fact]
    public async Task Shift_and_click_takes_the_range_and_another_one_takes_its_place()
    {
        ShowProject();
        await _mouse.ToggleAsync("task-12");

        await _mouse.ExtendToAsync("task-14");
        Assert.Equal(["task-12", "task-13", "task-14"], _mouse.SelectedIds);

        await _mouse.ExtendToAsync("task-11");
        Assert.Equal(["task-11", "task-12"], _mouse.SelectedIds);
    }

    [Fact]
    public async Task The_highlighted_task_counts_first_and_shift_with_an_arrow_goes_on_from_it()
    {
        ShowProject();
        await _keyboard.PressAsync(Shortcut.NextRow);
        await _keyboard.PressAsync(Shortcut.SelectDown);
        await _keyboard.PressAsync(Shortcut.SelectDown);
        Assert.Equal(["task-11", "task-12", "task-13"], _mouse.SelectedIds);
        Assert.Equal("task-13", _keyboard.Highlighted);

        await _keyboard.PressAsync(Shortcut.SelectUp);
        Assert.Equal(["task-11", "task-12"], _mouse.SelectedIds);

        await _keyboard.PressAsync(Shortcut.NextRow);
        Assert.Empty(_mouse.SelectedIds);
        Assert.Equal("task-13", _keyboard.Highlighted);
    }

    [Fact]
    public async Task The_open_task_counts_first_and_its_pane_stays_and_says_that_several_are_selected()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await page.Find("#task-13").ClickAsync();
        Assert.Empty(page.FindAll("#selection-note"));

        await _mouse.ToggleAsync("task-11");

        Assert.Equal(["task-11", "task-13"], _mouse.SelectedIds);
        Assert.Equal("2 tasks are selected. Changes made here reach only this one.", page.Find("#task-pane #selection-note").TextContent);

        await _keyboard.PressAsync(Shortcut.SelectDown);
        Assert.Contains("task-row-open", page.Find("#task-13").ClassList);
    }

    [Fact]
    public async Task It_stops_at_100_tasks_and_says_so()
    {
        AnswerProject(ProjectOf([], [.. Enumerable.Range(1, 120).Select(id => (long)id)]));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-10");

        await _mouse.ExtendToAsync("task-120");
        Assert.Equal(100, _mouse.SelectedIds.Count);
        Assert.Equal("task-109", _mouse.SelectedIds[^1]);
        Assert.Equal("You can select at most 100 tasks. The rest were left out.", _keys.Find("#shortcut-message").TextContent.Trim());

        await page.Find("#selection-clear").ClickAsync();
        await SelectAllAsync(page, $"select-{SECTION}");
        Assert.Equal(100, _mouse.SelectedIds.Count);
    }

    [Theory]
    [InlineData("en", "Select all tasks")]
    [InlineData("ar", "تحديد كل المهام")]
    public async Task The_menu_of_a_section_selects_its_tasks_and_a_folded_section_has_none_and_loses_them(string code, string words)
    {
        UseLanguage(code);
        AnswerProject(LAUNCH with { CanEdit = false });
        IRenderedComponent<ProjectPage> page = ShowProject();
        await page.Find("#select-31-button").ClickAsync();
        Assert.Equal(words, page.Find("#select-31-select").TextContent.Trim());
        await page.Find("#select-31-select").ClickAsync();
        Assert.Equal(["task-13", "task-14"], _mouse.SelectedIds);

        await page.Find("#section-fold-31").ClickAsync();
        Assert.Empty(_mouse.SelectedIds);
        Assert.Empty(page.FindAll("#select-31-button"));
    }

    [Fact]
    public async Task A_change_sends_every_task_once_and_the_Selection_stays_without_the_tasks_that_left()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13");
        AnswerProject(ProjectOf([11, 12], [14]));

        await page.Find("#selection-complete").ClickAsync();

        SelectionStatusForm sent = Assert.Single(Server.Sent<ISelectionService, SelectionStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal([11L, 13L], sent.TaskIds);
        Assert.Equal(WorkStatus.Done, sent.Status);
        Assert.Equal(["task-11"], _mouse.SelectedIds);

        foreach (string item in new[] { "setinprogress", "settodo", "follow", "stopfollowing" })
        {
            AnswerStanding(new SelectionStanding([], [], 0) { FollowedCount = item == "stopfollowing" ? 1 : 0 });
            await OpenMoreAsync(page);
            await page.Find($"#selection-{item}").ClickAsync();
        }

        Assert.Equal([WorkStatus.InProgress, WorkStatus.ToDo], Server.Sent<ISelectionService, SelectionStatusForm>(service => service.SetStatusAsync(default!, default)).Skip(1).Select(form => form.Status));
        Assert.Equal([11L], Assert.Single(Server.Sent<ISelectionService, IReadOnlyList<long>>(service => service.FollowAsync(default!, default))));
        Assert.Equal([11L], Assert.Single(Server.Sent<ISelectionService, IReadOnlyList<long>>(service => service.StopFollowingAsync(default!, default))));
    }

    [Theory]
    [InlineData("en", "1 selected task is gone, or you can no longer see it.")]
    [InlineData("ar", "مهمة محددة لم تعد موجودة أو لم يعد بإمكانك رؤيتها.")]
    public async Task A_dimmed_action_names_the_tasks_in_its_way_and_only_counts_those_out_of_sight(string code, string unseen)
    {
        UseLanguage(code);
        BlockingTask[] blocking = [new(12, "Task 12", Refusal.TaskDeleteNotAllowed), new(13, null, Refusal.UnknownTask)];
        AnswerStanding(new SelectionStanding([new BlockedAction(SelectionAction.MarkComplete, blocking)], [], 0));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-12", "task-13");
        Assert.Equal("true", page.Find("#selection-complete").GetAttribute("aria-disabled"));

        await page.Find("#selection-complete").ClickAsync();

        Assert.Equal(["selection-blocked"], _elements.OpenedDialogs);
        Assert.Equal("Task 12", Assert.Single(page.FindAll("#selection-blocking li bdi")).TextContent);
        Assert.Equal(unseen, page.Find("#selection-blocking-unseen").TextContent);
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.SetStatusAsync(default!, default)));

        AnswerStanding(new SelectionStanding([], [], 0));
        await page.Find("#selection-complete").ClickAsync();
        Assert.Single(Server.CallsTo<ISelectionService>(service => service.SetStatusAsync(default!, default)));
    }

    [Fact]
    public async Task A_change_refused_meanwhile_names_the_tasks_too()
    {
        Server.Fault<ISelectionService>(service => service.SetStatusAsync(default!, default), new SelectionRefusedException([new BlockingTask(11, "Task 11", Refusal.ProjectChangeNotAllowed)]));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-12");

        await page.Find("#selection-complete").ClickAsync();

        Assert.Equal(["selection-blocked"], _elements.OpenedDialogs);
        Assert.Contains("Task 11", page.Find("#selection-blocking").TextContent, StringComparison.Ordinal);
        Assert.Equal(["task-11", "task-12"], _mouse.SelectedIds);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Tags_are_added_and_taken_off_and_one_that_some_task_cannot_take_is_dimmed(string code)
    {
        UseLanguage(code);
        SelectionTag hero = new(new TagSummary(2, "Hero art", TagColour.Red), 1, [], []);
        SelectionTag villain = new(new TagSummary(3, "Villain", TagColour.Blue), 0, [new BlockingTask(12, "Task 12", Refusal.TagNotOffered)], []);
        AnswerStanding(new SelectionStanding([], [hero, villain], 0));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-12");
        await page.Find("#selection-tags-button").ClickAsync();
        Assert.Equal(["selection-remove-tag-2"], page.FindAll("#selection-tags-menu [aria-labelledby=selection-remove-tag-heading] button").Select(button => button.Id));
        Assert.Equal("true", page.Find("#selection-add-tag-3").GetAttribute("aria-disabled"));

        await page.Find("#selection-add-tag-2").ClickAsync();
        Assert.Equal("false", page.Find("#selection-tags-button").GetAttribute("aria-expanded"));
        await page.Find("#selection-tags-button").ClickAsync();
        await page.Find("#selection-remove-tag-2").ClickAsync();
        await page.Find("#selection-tags-button").ClickAsync();
        await page.Find("#selection-add-tag-3").ClickAsync();

        Assert.Equal(2, Assert.Single(Server.Sent<ISelectionService, SelectionTagForm>(service => service.AddTagAsync(default!, default))).TagId);
        Assert.Equal(2, Assert.Single(Server.Sent<ISelectionService, SelectionTagForm>(service => service.RemoveTagAsync(default!, default))).TagId);
        Assert.Equal(["selection-blocked"], _elements.OpenedDialogs);
        Assert.NotNull(page.Find("#selection-blocking"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Deleting_tasks_rules_use_waits_for_the_rules_and_names_them(string code)
    {
        UseLanguage(code);
        AnswerStanding(new SelectionStanding([], [], 0));
        TaskCompletionSource<RulesAndFormsInUse> held = Server.Hold<IRuleUseService, RulesAndFormsInUse>(service => service.FindRulesAndFormsUsingAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13");
        await OpenMoreAsync(page);

        await page.Find("#selection-delete").ClickAsync();
        Assert.True(page.Find("#selection-delete-confirm").HasAttribute("disabled"));
        held.SetResult(new RulesAndFormsInUse([new RuleInUse(4, "Tag it", "Launch", HasToStop: true)], 0, 0));

        page.WaitForAssertion(() => Assert.False(page.Find("#selection-delete-confirm").HasAttribute("disabled")));
        page.AssertNamesRuleUse(Server, ("selection-delete-uses-rules", RuleThing.Task, [11, 13]));
    }

    [Theory]
    [InlineData("en", "Delete 2 tasks?", "3 subtasks go too.")]
    [InlineData("ar", "حذف مهمتين؟", "تُحذف معها 3 مهام فرعية.")]
    public async Task Deleting_asks_first_with_the_number_of_tasks_and_subtasks(string code, string title, string subtasks)
    {
        UseLanguage(code);
        AnswerStanding(new SelectionStanding([], [], 3));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13");
        await OpenMoreAsync(page);
        await page.Find("#selection-delete").ClickAsync();

        Assert.Equal(["selection-delete-dialog"], _elements.OpenedDialogs);
        Assert.Equal(title, page.Find("#selection-delete-dialog h2").TextContent);
        Assert.Equal(subtasks, page.Find("#selection-delete-subtasks").TextContent);
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.DeleteAsync(default!, default)));
        AnswerProject(ProjectOf([12], [14]));

        await page.Find("#selection-delete-confirm").ClickAsync();

        Assert.Equal([11L, 13L], Assert.Single(Server.Sent<ISelectionService, IReadOnlyList<long>>(service => service.DeleteAsync(default!, default))));
        Assert.Empty(page.FindAll("#selection-bar"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Delete_waits_until_it_is_known_what_the_person_may_do(string code)
    {
        UseLanguage(code);
        TaskCompletionSource<SelectionStanding> standing = Server.Hold<ISelectionService, SelectionStanding>(service => service.GetStandingAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();
        Task selecting = _mouse.ToggleAsync("task-11", "task-13");
        Task opening = OpenMoreAsync(page);
        Assert.True(page.Find("#selection-delete").HasAttribute("disabled"));

        standing.SetResult(new SelectionStanding([], [], 0));
        await selecting;
        await opening;

        page.WaitForAssertion(() => Assert.False(page.Find("#selection-delete").HasAttribute("disabled")));
        await page.Find("#selection-delete").ClickAsync();
        Assert.Equal(["selection-delete-dialog"], _elements.OpenedDialogs);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Delete_asks_once_nothing_is_in_its_way_any_more(string code)
    {
        UseLanguage(code);
        AnswerStanding(new SelectionStanding([new BlockedAction(SelectionAction.Delete, [new BlockingTask(13, "Task 13", Refusal.TaskDeleteNotAllowed)])], [], 0));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13");
        await OpenMoreAsync(page);
        Assert.Equal("true", page.Find("#selection-delete").GetAttribute("aria-disabled"));
        AnswerStanding(new SelectionStanding([], [], 3));

        await page.Find("#selection-delete").ClickAsync();

        Assert.Equal(["selection-delete-dialog"], _elements.OpenedDialogs);
        Assert.NotNull(page.Find("#selection-delete-subtasks"));
        Assert.Empty(Server.CallsTo<ISelectionService>(service => service.DeleteAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", 0, "2 selected tasks have expected deliverables missing.")]
    [InlineData("ar", 0, "في مهمتين محددتين مُخرَجات مطلوبة لم تُسلَّم.")]
    [InlineData("en", 1, "1 selected task still waits on open blocking tasks. 2 selected tasks have expected deliverables missing.")]
    public async Task Completing_tasks_with_items_missing_asks_once_with_how_many_they_are(string code, int waiting, string words)
    {
        UseLanguage(code);
        AnswerStanding(new SelectionStanding([], [], 0) { WaitingToCompleteCount = waiting, MissingExpectedCount = 2 });
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13", "task-14");

        await page.Find("#selection-complete").ClickAsync();
        Assert.Equal(words, string.Join(' ', page.Find("#selection-status-warning span").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        await page.Find("#selection-status-cancel").ClickAsync();
        Assert.Empty(SentStatuses());

        await page.Find("#selection-complete").ClickAsync();
        await page.Find("#selection-status-anyway").ClickAsync();
        Assert.Equal(WorkStatus.Done, Assert.Single(SentStatuses()).Status);
    }

    [Theory]
    [InlineData("en", WorkStatus.Done, "2 selected tasks still wait on open blocking tasks.", "Complete anyway")]
    [InlineData("ar", WorkStatus.Done, "ما زالت مهمتان محددتان تنتظران مهام معترضة مفتوحة.", "أكمل على أي حال")]
    [InlineData("en", WorkStatus.InProgress, "1 selected task still waits on open blocking tasks.", "Start anyway")]
    [InlineData("ar", WorkStatus.InProgress, "ما زالت مهمة محددة تنتظر مهام معترضة مفتوحة.", "ابدأ على أي حال")]
    public async Task Starting_or_completing_tasks_that_wait_asks_once_for_all(string code, WorkStatus status, string words, string anyway)
    {
        UseLanguage(code);
        AnswerStanding(new SelectionStanding([], [], 0) { WaitingToStartCount = 1, WaitingToCompleteCount = 2 });
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13", "task-14");

        await AskAsync();
        Assert.Equal(words, page.Find("#selection-status-warning span").TextContent.Trim());
        Assert.Equal(anyway, page.Find("#selection-status-anyway").TextContent.Trim());
        AssertFitsAPhone(page);
        await page.Find("#selection-status-cancel").ClickAsync();
        Assert.Empty(page.FindAll("#selection-status-warning"));
        Assert.Empty(SentStatuses());

        await AskAsync();
        await page.Find("#selection-status-anyway").ClickAsync();
        Assert.Empty(page.FindAll("#selection-status-warning"));
        SelectionStatusForm sent = Assert.Single(SentStatuses());
        Assert.Equal(status, sent.Status);
        Assert.Equal([11L, 13L, 14L], sent.TaskIds);

        async Task AskAsync()
        {
            if (status == WorkStatus.InProgress)
                await OpenMoreAsync(page);

            await page.Find(status == WorkStatus.InProgress ? "#selection-setinprogress" : "#selection-complete").ClickAsync();
        }

    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task A_task_renamed_meanwhile_is_copied_with_its_new_name(string code)
    {
        UseLanguage(code);
        AnswerStanding(Named("Rig"));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11");
        AnswerStanding(Named("Rig the cape"));
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, LAUNCH.Id)));

        await _keyboard.PressAsync(Shortcut.CopySelection);
        Assert.Equal("Rig the cape", Assert.Single(_clipboard.Links).Name);

        AnswerStanding(Named("Rig the mask"));
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, LAUNCH.Id)));
        await page.Find("#selection-copy").ClickAsync();
        Assert.Equal("Rig the mask", Assert.Single(_clipboard.Links).Name);
    }

    [Theory]
    [InlineData("en", false)]
    [InlineData("ar", false)]
    [InlineData("en", true)]
    public async Task A_copy_made_while_the_pane_saves_a_new_name_waits_for_it(string code, bool isRefused)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(default, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Id = 11 });
        AnswerStanding(Named("Rig"));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await page.Find("#task-11").ClickAsync();
        await _mouse.ToggleAsync("task-13");
        await _mouse.ToggleAsync("task-13");
        TaskCompletionSource<object?> saving = Server.Hold<ITaskService>(service => service.RenameTaskAsync(default!, default));
        await page.Find("#task-name").ChangeAsync("Rig the cape");
        Task renaming = page.Find("#task-name-form").SubmitAsync();

        Task copying = page.Find("#selection-copy").ClickAsync();
        Assert.Empty(_clipboard.Links);
        AnswerStanding(Named(isRefused ? "Rig" : "Rig the cape"));
        if (isRefused)
            saving.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));
        else
            saving.SetResult(null);

        await renaming;
        await copying;
        Assert.Equal(isRefused ? "Rig" : "Rig the cape", Assert.Single(_clipboard.Links).Name);
    }

    [Theory]
    [InlineData("en", false, "2 tasks copied")]
    [InlineData("ar", false, "نُسخت مهمتان")]
    [InlineData("en", true, "The browser blocked copying.")]
    [InlineData("ar", true, "منع المتصفح النسخ.")]
    public async Task Names_and_links_are_copied_from_the_bar_and_with_the_key(string code, bool isBlocked, string words)
    {
        UseLanguage(code);
        _clipboard.IsBlocked = isBlocked;
        AnswerStanding(new SelectionStanding([], [], 0) { Links = [new SelectedTaskLink(11, "Task 11", "/projects/1?task=11"), new SelectedTaskLink(13, "Task 13", "/projects/1?task=13")] });
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13");

        await _keyboard.PressAsync(Shortcut.CopySelection);
        CopiedLink[] links = [new("Task 11", "http://localhost/projects/1?task=11"), new("Task 13", "http://localhost/projects/1?task=13")];
        Assert.Equal(links, _clipboard.Links);
        Assert.Equal(words, _keys.Find("#shortcut-message").TextContent.Trim());

        await page.Find("#selection-copy").ClickAsync();
        Assert.Equal(links, _clipboard.Links);
        Assert.Equal(2, _mouse.SelectedIds.Count);
    }

    [Fact]
    public async Task It_ends_with_a_plain_click_Enter_or_a_filter_and_not_when_the_pane_closes_or_the_order_changes()
    {
        string address = ProjectLink.PathOf(LAUNCH.Id);
        Navigation.NavigateTo(ProjectLink.TaskPathOf(LAUNCH.Id, 13));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13");
        await _mouse.ClickAsync();
        Assert.Empty(_mouse.SelectedIds);

        await _mouse.ToggleAsync("task-11", "task-14");
        await _keyboard.PressAsync(Shortcut.OpenRow);
        Assert.Empty(_mouse.SelectedIds);

        await _mouse.ToggleAsync("task-11");
        await page.InvokeAsync(() => Navigation.NavigateTo(address));
        await page.InvokeAsync(() => Navigation.NavigateTo($"{address}?sort=DueDate"));
        Assert.NotEmpty(_mouse.SelectedIds);

        await page.InvokeAsync(() => Navigation.NavigateTo($"{address}?sort=DueDate".WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late)))));
        Assert.Empty(_mouse.SelectedIds);
    }

    [Fact]
    public async Task It_ends_when_other_tasks_of_the_project_are_shown()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await _mouse.ToggleAsync("task-11", "task-13");
        await page.Find("#show-tasks-button").ClickAsync();

        await page.Find("#task-filter-Incomplete").ChangeAsync("on");

        Assert.Empty(_mouse.SelectedIds);
    }

    [Fact]
    public async Task Cards_of_the_board_are_selected_and_another_tab_ends_it()
    {
        Navigation.NavigateTo(ProjectLink.BoardPathOf(LAUNCH.Id));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await SelectAllAsync(page, $"select-{SECTION}");
        await _mouse.ToggleAsync("board-task-11");
        Assert.Equal(["board-task-11", "board-task-13", "board-task-14"], _mouse.SelectedIds);

        await page.InvokeAsync(() => Navigation.NavigateTo($"{ProjectLink.PathOf(LAUNCH.Id)}?view=list"));

        Assert.Empty(_mouse.SelectedIds);
        Assert.Contains("task-11", _mouse.RowIds);
    }

    [Theory]
    [InlineData("list", "my-task-")]
    [InlineData("board", "my-card-")]
    public async Task My_Tasks_are_selected_with_those_in_open_folds(string view, string prefix)
    {
        MyTaskGroup recent = MyTaskLists.Group(Mine(11), Mine(12)) with { CompletedThisWeek = [Mine(19)], OpenFolds = [MyTaskFoldKind.CompletedThisWeek] };
        MyTaskGroup later = MyTaskLists.Group(Mine(13)) with { SectionId = 5, Name = "Later" };
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([recent, later]));
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}?view={view}");
        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(new SignedInPerson(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));

        await SelectAllAsync(page, "select-recently-assigned");
        Assert.Equal([$"{prefix}11", $"{prefix}12", $"{prefix}19"], _mouse.SelectedIds);

        await page.Find("#my-section-actions-5-button").ClickAsync();
        await page.Find("#my-section-actions-5-select").ClickAsync();
        Assert.Equal(4, _mouse.SelectedIds.Count);

        static MyTaskRow Mine(long id) => new(Row(id), null, true);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Requests_of_an_Intake_and_tasks_found_are_selected_and_other_results_are_not(string code)
    {
        UseLanguage(code);
        IRenderedComponent<IntakePage> intake = Render<IntakePage>(parameters => parameters.Add(page => page.TeamId, 1));
        await SelectAllAsync(intake, "select-intake-1");
        Assert.Equal(["intake-task-21"], _mouse.SelectedIds);
        AssertFitsAPhone(intake);

        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty with
        {
            Tasks = new SearchGroup<TaskResult>([new TaskResult(21, "Set up the rig", WorkStatus.ToDo, 1, "Launch"), new TaskResult(22, "Rig the cape", WorkStatus.ToDo, 1, "Launch")], 2),
            Projects = new SearchGroup<ProjectSummary>([DefaultServerAnswers.PROJECTS[0]], 1),
        });
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig")));
        IRenderedComponent<SearchPage> search = Render<SearchPage>();
        await SelectAllAsync(search, "select-found-tasks");

        Assert.Equal(["search-task-21", "search-task-22"], _mouse.RowIds);
        Assert.Equal(_mouse.RowIds, _mouse.SelectedIds);
    }

    private static SelectionStanding Named(string name) => new([], [], 0) { Links = [new SelectedTaskLink(11, name, "/projects/1?task=11") { ProjectId = LAUNCH.Id }] };

    private static TaskRow Row(long id) => new(id, $"Task {id}", WorkStatus.ToDo, 0);

    private static ProjectDetail ProjectOf(long[] loose, long[] polish) => DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [new SectionView(null, null, [.. loose.Select(Row)]), new SectionView(SECTION, "Polish", [.. polish.Select(Row)])],
    };

    private static string Count(IRenderedComponent<IComponent> page) => page.Find("#selection-count[role=status]").TextContent;

    private static async Task SelectAllAsync(IRenderedComponent<IComponent> page, string menu)
    {
        await page.Find($"#{menu}-button").ClickAsync();
        await page.Find($"#{menu}-select").ClickAsync();
    }

    private static Task OpenMoreAsync(IRenderedComponent<IComponent> page) => page.Find("#selection-more-button").ClickAsync();

    private void AnswerProject(ProjectDetail detail) => Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), detail);

    private void AnswerStanding(SelectionStanding standing) => Server.Answer<ISelectionService, SelectionStanding>(service => service.GetStandingAsync(default!, default), standing);

    private IReadOnlyList<SelectionStatusForm> SentStatuses() => Server.Sent<ISelectionService, SelectionStatusForm>(service => service.SetStatusAsync(default!, default));

    private IRenderedComponent<ShortcutKeys> ShowKeys() => Render<ShortcutKeys>(parameters => parameters.Add(keys => keys.Me, DefaultServerAnswers.ADMIN));

    private IRenderedComponent<ProjectPage> ShowProject()
    {
        _keys = ShowKeys();
        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, LAUNCH.Id));
    }
}
