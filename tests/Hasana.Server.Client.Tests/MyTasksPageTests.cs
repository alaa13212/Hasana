using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class MyTasksPageTests : LocalisedContextBase
{
    private const long ME = 1;

    private static readonly DateOnly DUE = new(2026, 12, 10);

    private static readonly MyTaskGroup RECENT = new(null, null,
        [
            new MyTaskRow(new TaskRow(11, "Rig the cape", WorkStatus.ToDo, 0), null, true, true),
            new MyTaskRow(new TaskRow(12, "Judge the walk", WorkStatus.InProgress, 0), null, false) { Owed = [new OwedOfKind(OwedKind.Review, 1, DUE), new OwedOfKind(OwedKind.Decision, 2, DUE.AddDays(4))] },
            new MyTaskRow(new TaskRow(13, "Pick a palette", WorkStatus.ToDo, 0), null, true),
        ],
        [new MyTaskRow(new TaskRow(21, "Wait for sound", WorkStatus.InProgress, 0), null, true) { WaitsOn = [new WaitedOn("Sara Nasser"), new WaitedOn(null)] }],
        [new MyTaskRow(new TaskRow(31, "Block the shot", WorkStatus.Done, 0), null, true)],
        []);

    private static readonly MyTaskGroup LATER = MyTaskLists.Group(new MyTaskRow(new TaskRow(14, "Light the set", WorkStatus.ToDo, 0), null, true)) with { SectionId = 5, Name = "Later" };

    private static readonly MyTaskGroup OTHER = MyTaskLists.Group(new MyTaskRow(new TaskRow(16, "Hang the lamp", WorkStatus.ToDo, 0), null, true)) with { SectionId = 6, Name = "Later" };

    private static readonly MyTasks MINE = new([RECENT]);

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubBrowserDocument _document = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public MyTasksPageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserDocument>(_document);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(DUE.AddDays(-2), new TimeOnly(9, 0), TimeSpan.Zero)));
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MINE);
    }

    [Fact]
    public void Without_a_connection_a_fold_opens_on_this_page_only()
    {
        IRenderedComponent<MyTasksPage> page = Render<MyTasksPage>();
        Services.GetRequiredService<IConnection>().Lose();

        page.Find("#waiting-recently-assigned-fold").Click();

        Assert.Equal("true", page.Find("#waiting-recently-assigned-fold").GetAttribute("aria-expanded"));
        Assert.Empty(Server.CallsTo<IMyWorkService>(service => service.SetFoldAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Recently assigned", "Waiting on others", "Completed this week", "Back to you", "Waiting on Sara Nasser, Private task")]
    [InlineData("ar", "المسندة حديثًا", "بانتظار الآخرين", "المكتمل هذا الأسبوع", "عادت إليك", "بانتظار Sara Nasser، مهمة خاصة")]
    public void Each_group_shows_what_is_ones_move_and_folds_away_what_waits_and_what_is_completed(string code, string recent, string waiting, string completed, string back, string waitsOn)
    {
        UseLanguage(code);
        AnswerMine(RECENT, LATER);

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(["my-recently-assigned", "my-section-5"], page.FindAll(".task-section").Select(section => section.Id));
        Assert.Equal((recent, "3"), (page.Find("#my-recently-assigned h2").TextContent.Trim(), page.Find("#my-recently-assigned .section-heading .section-count").TextContent));
        Assert.Equal(["my-task-11", "my-task-12", "my-task-13"], page.FindAll("#my-recently-assigned-tasks > li").Select(item => item.Id));
        Assert.Equal(["my-task-14"], page.FindAll("#my-section-5-tasks > li").Select(item => item.Id));
        Assert.Equal([(waiting, "1"), (completed, "1")], page.FindAll(".my-task-fold-button").Select(fold => (fold.Children[1].TextContent, fold.Children[2].TextContent)));
        Assert.All(page.FindAll(".my-task-fold-button"), fold => Assert.Equal("false", fold.GetAttribute("aria-expanded")));
        Assert.Empty(page.FindAll("#my-task-21, #my-task-31"));
        Assert.Equal(back, page.Find("#my-task-11 .back-mark").TextContent);
        Assert.Single(page.FindAll(".back-mark"));

        AnswerMine(RECENT with { OpenFolds = [MyTaskFoldKind.WaitingOnOthers, MyTaskFoldKind.CompletedThisWeek] }, LATER);
        page.Find("#waiting-recently-assigned-fold").Click();

        Assert.Equal(["my-task-21"], page.FindAll("#waiting-recently-assigned-tasks > li").Select(item => item.Id));
        Assert.Equal(["my-task-31"], page.FindAll("#completed-recently-assigned-tasks > li").Select(item => item.Id));
        Assert.Equal(waitsOn, PlainText(page.Find("#my-task-21 .waits-on")));
        Assert.Empty(page.FindAll("#my-task-21 [data-drag-handle], #my-task-31 [data-drag-handle]"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_fold_opened_is_kept_by_the_server_and_opens_the_next_time()
    {
        UseLanguage("en");
        AnswerMine(RECENT with { OpenFolds = [MyTaskFoldKind.CompletedThisWeek] }, LATER with { WaitingOnOthers = RECENT.WaitingOnOthers });

        IRenderedComponent<MyTasksPage> page = Show();
        Assert.Equal("true", page.Find("#completed-recently-assigned-fold").GetAttribute("aria-expanded"));
        page.Find("#completed-recently-assigned-fold").Click();
        page.Find("#waiting-section-5-fold").Click();

        Assert.Equal([(null, MyTaskFoldKind.CompletedThisWeek, false), ((long?)5, MyTaskFoldKind.WaitingOnOthers, true)],
            Server.Sent<IMyWorkService, FoldMyTasksForm>(service => service.SetFoldAsync(default!, default)).Select(form => (form.SectionId, form.Fold, form.IsOpen)));
    }


    [Theory]
    [InlineData("en", "", "#my-task-12", "Review due 10 Dec", "2 · Answer by 14 Dec", "2 decisions you owe")]
    [InlineData("ar", "", "#my-task-12", "المراجعة مطلوبة بحلول 10 ديسمبر", "2 · الرد بحلول 14 ديسمبر", "قراران مطلوبان منك")]
    [InlineData("en", "?view=board", "#my-card-12", "Review due 10 Dec", "2 · Answer by 14 Dec", "2 decisions you owe")]
    [InlineData("ar", "?view=board", "#my-card-12", "المراجعة مطلوبة بحلول 10 ديسمبر", "2 · الرد بحلول 14 ديسمبر", "قراران مطلوبان منك")]
    public void A_task_names_the_review_and_the_decisions_owed_on_it_each_with_its_date(string code, string layout, string row, string review, string decisions, string inFull)
    {
        UseLanguage(code);
        Navigation.NavigateTo($"/my-tasks{layout}");

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal([review, decisions], page.FindAll($"{row} .owed-mark").Select(mark => mark.TextContent.Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim()));
        Assert.Contains(Written(DUE), page.Find($"{row} .owed-mark").GetAttribute("title"));
        Assert.StartsWith(inFull, page.FindAll($"{row} .owed-mark")[1].GetAttribute("title"));
        Assert.Equal(2, page.FindAll(".owed-mark").Count);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Name", "Project", "Due date", "Status")]
    [InlineData("ar", "الاسم", "المشروع", "تاريخ الاستحقاق", "الحالة")]
    public void The_list_heads_its_columns_and_names_the_project_of_each_task(string code, string name, string project, string due, string status)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            new MyTasks([RECENT with { YourMove = [RECENT.YourMove[0] with { ProjectId = 1, ProjectName = "Spring release" }, RECENT.YourMove[1]] }]));

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal([name, project, due, status], page.FindAll(".task-table-head > *").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("Spring release", page.Find("#my-task-11 .task-cell-lead").TextContent.Trim());
        Assert.Empty(page.Find("#my-task-12 .task-cell-lead").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Back to you")]
    [InlineData("ar", "عادت إليك")]
    public void A_folded_group_stays_so_and_its_heading_still_tells_of_a_task_that_came_back(string code, string back)
    {
        UseLanguage(code);
        AnswerMine(RECENT, LATER);
        IRenderedComponent<MyTasksPage> page = Show();
        Assert.Empty(page.FindAll(".section-heading .back-mark"));

        AnswerMine(RECENT with { IsFolded = true }, LATER with { IsFolded = true });
        page.Find("#my-recently-assigned-fold").Click();

        Assert.Equal([(null, MyTaskFoldKind.WholeGroup, false)],
            Server.Sent<IMyWorkService, FoldMyTasksForm>(service => service.SetFoldAsync(default!, default)).Select(form => (form.SectionId, form.Fold, form.IsOpen)));
        Assert.All([page, Show()], shown =>
        {
            Assert.True(shown.Find("div:has(> #my-recently-assigned-tasks)").HasAttribute("hidden"));
            Assert.Equal(back, shown.Find("#my-recently-assigned .section-heading .back-mark").TextContent);
            Assert.Empty(shown.FindAll("#my-section-5 .section-heading .back-mark"));
        });
    }


    [Theory]
    [InlineData("en", "Nothing is your move.", "Drag tasks here to keep them in this section")]
    [InlineData("ar", "لا شيء بانتظارك.", "اسحب المهام إلى هنا لتبقى في هذا القسم")]
    public void A_group_with_no_move_says_so_and_shows_no_empty_fold(string code, string nothing, string dropHere)
    {
        UseLanguage(code);
        AnswerMine(MyTaskLists.Group(), LATER with { YourMove = [] });

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(nothing, page.Find("#my-recently-assigned-tasks > li.list-empty").TextContent.Trim());
        Assert.Equal(dropHere, page.Find("#my-section-5-tasks > li.list-empty").TextContent.Trim());
        Assert.Empty(page.FindAll(".my-task-fold"));
        Assert.True(_dragging.IsDragging);
    }


    [Theory]
    [InlineData("en", "Nothing here is your move.")]
    [InlineData("ar", "لا شيء هنا بانتظارك.")]
    public void An_empty_Recently_assigned_does_not_say_that_nothing_is_ones_move_while_a_section_holds_some(string code, string nothingHere)
    {
        UseLanguage(code);
        AnswerMine(MyTaskLists.Group(), LATER);

        Assert.Equal(nothingHere, Show().Find("#my-recently-assigned-tasks > li.list-empty").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", true, "No task here that is your move matches the filter.")]
    [InlineData("ar", true, "لا مهمة هنا بانتظارك تطابق عامل التصفية.")]
    [InlineData("en", false, "No task that is your move matches the filter.")]
    [InlineData("ar", false, "لا مهمة بانتظارك تطابق عامل التصفية.")]
    public void A_filtered_group_with_only_folds_tells_whether_a_task_elsewhere_matches(string code, bool isElsewhere, string empty)
    {
        UseLanguage(code);
        AnswerMine(RECENT with { YourMove = [] }, isElsewhere ? LATER : LATER with { YourMove = [] });
        Navigation.NavigateTo(MyTasksPage.ROUTE.WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))));

        Assert.Equal(empty, Show().Find("#my-recently-assigned-tasks").TextContent.Trim());
    }

    [Fact]
    public async Task Dragging_a_task_into_a_section_of_ones_own_sends_the_section_and_the_task_it_goes_before()
    {
        UseLanguage("en");
        AnswerMine(RECENT, LATER);
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal("Later", page.Find("#my-section-5 h2").TextContent.Trim());
        Assert.Equal("5", page.Find("#my-section-5-tasks").GetAttribute("data-section-id"));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, 5, 1)));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(13, 5, 2)));

        Assert.Equal([(11L, (long?)5, (long?)14), (13L, 5, null)],
            Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default)).Select(form => (form.TaskId, form.SectionId, form.BeforeTaskId)));
    }

    [Fact]
    public void An_empty_section_of_ones_own_still_takes_dropped_tasks_and_can_be_removed()
    {
        UseLanguage("en");
        AnswerMine(RECENT, LATER with { YourMove = [] });
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal("5", page.Find("#my-section-5-tasks").GetAttribute("data-section-id"));
        OpenMenu(page, "my-section-actions-5");
        page.Find("#my-section-remove-5").Click();

        Assert.Equal([5L], Server.Sent<IMyWorkService, long>(service => service.RemoveSectionAsync(default, default)));
    }

    [Fact]
    public void Adding_a_section_sends_its_name()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();

        page.Find("#add-my-section-name").Change("Next sprint");
        page.Find("#add-my-section-form").Submit();

        Assert.Equal(["Next sprint"], Server.Sent<IMyWorkService, NewMyTaskSectionForm>(service => service.AddSectionAsync(default!, default)).Select(form => form.Name));
    }

    [Theory]
    [InlineData("en", "Recently assigned", "Waiting on Sara Nasser, Private task")]
    [InlineData("ar", "المسندة حديثًا", "بانتظار Sara Nasser، مهمة خاصة")]
    public void The_board_shows_a_column_per_group_that_takes_drops_above_its_folds(string code, string recent, string waitsOn)
    {
        UseLanguage(code);
        AnswerMine(RECENT with { OpenFolds = [MyTaskFoldKind.WaitingOnOthers] }, LATER with { YourMove = [] });
        Navigation.NavigateTo("/my-tasks?view=board");
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(["my-column-recently-assigned", "my-column-section-5"], page.FindAll(".board-column").Select(column => column.Id));
        Assert.Equal([$"{recent}3", "Later0"], page.FindAll(".board-column .section-title").Select(PlainText));
        Assert.Equal(["my-column-cards-recently-assigned", "my-column-cards-section-5"], page.FindAll("[data-drop-list]").Select(list => list.Id));
        Assert.Equal(["my-card-11", "my-card-12", "my-card-13"], page.FindAll("#my-column-cards-recently-assigned > article").Select(card => card.Id));
        Assert.Single(page.FindAll("#my-card-11 .back-mark"));
        Assert.Equal(waitsOn, PlainText(page.Find("#my-column-waiting-recently-assigned #my-card-21 .waits-on")));
        Assert.False(page.Find("#my-card-21").HasAttribute("data-drag-id"));
        Assert.Equal("false", page.Find("#my-column-completed-recently-assigned-fold").GetAttribute("aria-expanded"));
        AssertFitsAPhone(page);
    }


    [Fact]
    public void Opening_a_card_keeps_the_board()
    {
        UseLanguage("en");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{MyTasksPage.ROUTE}?view=board");

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal($"{MyTasksPage.ROUTE}?view=board&task=11", page.Find("#my-card-11 a.row-link").GetAttribute("href"));
    }

    [Fact]
    public void A_quick_filter_writes_its_filter_into_the_address_and_a_second_click_clears_it()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();

        page.Find("#quick-Late").Click();
        Assert.Contains("filter=", Navigation.Uri);

        page.WaitForAssertion(() => Assert.Equal("true", page.Find("#quick-Late").GetAttribute("aria-pressed")));
        page.Find("#quick-Late").Click();
        Assert.DoesNotContain("filter=", Navigation.Uri);
    }

    [Fact]
    public async Task Dragging_a_task_sends_the_task_it_now_goes_before()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(13, null, 1)));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, null, 3)));

        Assert.Equal([(13L, (long?)11), (11L, null)],
            Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default)).Select(form => (form.TaskId, form.BeforeTaskId)));
    }

    [Fact]
    public void The_arrow_keys_move_a_task_one_place()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();

        page.Find("#my-task-handle-13").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        page.Find("#my-task-handle-11").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        MoveMyTaskForm sent = Assert.Single(Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default)));
        Assert.Equal((13L, 12L), (sent.TaskId, sent.BeforeTaskId));
    }

    [Fact]
    public void A_task_the_person_only_answers_for_cannot_be_completed_here()
    {
        UseLanguage("en");

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.False(page.Find("#check-11").HasAttribute("aria-disabled"));
        Assert.Equal("true", page.Find("#check-12").GetAttribute("aria-disabled"));
        Assert.Empty(page.FindAll("#my-task-12 button:not([aria-disabled]):not([data-drag-handle], .sheet-menu-button)"));
    }

    [Fact]
    public async Task A_live_My_Tasks_change_reads_my_tasks_again()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MyTaskLists.Of());

        await page.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(new LiveItem(LiveItemKind.MyWork, ME)));

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#my-recently-assigned-tasks > li[data-drag-id]")));
    }

    [Theory]
    [InlineData("en", "You have no open tasks", "Add task")]
    [InlineData("ar", "ليست لديك مهام مفتوحة", "إضافة مهمة")]
    public void Without_any_task_the_list_says_what_shows_there_and_a_task_can_be_added(string code, string heading, string add)
    {
        UseLanguage(code);
        AnswerMine(MyTaskLists.Group());

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(heading, page.Find("#no-tasks-of-mine h2").TextContent);
        Assert.Empty(page.FindAll(".my-task-table"));
        Assert.Equal(add, page.Find("#add-my-task").TextContent.Trim());
        page.Find("#add-my-task").Click();
        Assert.NotEmpty(page.FindAll("#new-task-pane"));
    }

    [Fact]
    public void A_section_the_person_made_shows_while_it_holds_no_task()
    {
        AnswerMine(MyTaskLists.Group(), MyTaskLists.Group() with { SectionId = 5, Name = "Later" });

        Assert.Empty(Show().FindAll("#no-tasks-of-mine"));
    }

    [Theory]
    [InlineData("en", "Section \u2068Later\u2069 removed. Its tasks are in Recently assigned.")]
    [InlineData("ar", "أُزيل القسم \u2068Later\u2069. مهامه الآن في المسندة حديثًا.")]
    public async Task Removing_a_section_asks_nothing_and_offers_to_put_it_back(string code, string words)
    {
        UseLanguage(code);
        AnswerMine(RECENT, LATER);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<MyTasksPage> page = Show();
        OpenMenu(page, "my-section-actions-5");
        AnswerMine(RECENT);

        page.Find("#my-section-remove-5").Click();

        Assert.Empty(page.FindAll("#my-section-5"));
        Assert.Contains(words, message.Markup);
        AnswerMine(RECENT, LATER);
        await message.Find("#undo-button").ClickAsync(new MouseEventArgs());
        Assert.Equal([5L], Server.Sent<IMyWorkService, long>(service => service.RestoreSectionAsync(default, default)));
        Assert.Single(page.FindAll("#my-section-5"));
    }

    [Theory]
    [InlineData("en", "", "Rename section", "Select all tasks", "Move up", "Move down", "Remove")]
    [InlineData("ar", "", "إعادة تسمية القسم", "تحديد كل المهام", "نقل لأعلى", "نقل لأسفل", "إزالة")]
    [InlineData("en", "?view=board", "Rename section", "Select all tasks", "Move up", "Move down", "Remove")]
    [InlineData("ar", "?view=board", "إعادة تسمية القسم", "تحديد كل المهام", "نقل لأعلى", "نقل لأسفل", "إزالة")]
    public void The_menu_of_a_section_renames_moves_and_removes_it_and_that_of_Recently_assigned_only_selects(string code, string layout, params string[] actions)
    {
        UseLanguage(code);
        AnswerMine(RECENT, LATER, OTHER);
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}{layout}");
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(["select-recently-assigned-button", "my-section-actions-5-button", "my-section-actions-6-button"], page.FindAll(".section-tools .sheet-menu-button").Select(button => button.Id));
        OpenMenu(page, "my-section-actions-5");
        Assert.Equal(actions, page.FindAll("#my-section-actions-5-menu button").Select(button => button.TextContent.Trim()));
        Assert.True(page.Find("#my-section-up-5").HasAttribute("disabled"));

        page.Find("#my-section-down-5").Click();
        OpenMenu(page, "my-section-actions-5");
        page.Find("#my-section-rename-5").Click();
        page.Find(".section-name-box").Input("Soon");
        page.Find(".section-name-box").KeyDown("Enter");

        Assert.Equal([(5L, 1)], SectionMoves());
        Assert.Equal([(5L, "Soon")], Server.Sent<IMyWorkService, RenameMyTaskSectionForm>(service => service.RenameSectionAsync(default!, default)).Select(form => (form.SectionId, form.Name)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?view=board")]
    public async Task A_section_is_reordered_by_dragging_its_heading_or_with_the_arrow_keys_on_its_handle(string layout)
    {
        UseLanguage("en");
        AnswerMine(RECENT, LATER, OTHER);
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}{layout}");
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(["5", "6"], page.FindAll("[data-section-list] > [data-drag-id]").Select(section => section.GetAttribute("data-drag-id")));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(6, null, 1, true)));
        page.Find("#my-section-handle-5").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        page.Find("#my-section-handle-5").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        Assert.Equal([(6L, -1), (5L, 1)], SectionMoves());
    }

    [Theory]
    [InlineData("en", "", "Move to section")]
    [InlineData("ar", "", "نقل إلى قسم")]
    [InlineData("en", "?view=board", "Move to section")]
    [InlineData("ar", "?view=board", "نقل إلى قسم")]
    public void The_menu_of_a_task_moves_it_one_place_or_on_top_of_another_group(string code, string layout, string moveToSection)
    {
        UseLanguage(code);
        AnswerMine(RECENT, LATER, OTHER);
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}{layout}");
        IRenderedComponent<MyTasksPage> page = Show();

        OpenMenu(page, "my-task-actions-11");
        Assert.True(page.Find("#my-task-actions-11-up").HasAttribute("disabled"));
        Assert.Equal(moveToSection, page.Find("#my-task-actions-11-sections").TextContent);
        Assert.Equal(["my-task-actions-11-to-5", "my-task-actions-11-to-6"], page.FindAll("#my-task-actions-11-menu [role=group] button").Select(button => button.Id));
        page.Find("#my-task-actions-11-down").Click();
        OpenMenu(page, "my-task-actions-11");
        page.Find("#my-task-actions-11-to-6").Click();
        OpenMenu(page, "my-task-actions-14");
        page.Find("#my-task-actions-14-to-recent").Click();

        Assert.Equal([(11L, null, 13L, false), (11L, 6L, null, true), (14L, null, null, true)], TaskMoves());
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_task_that_waits_moves_by_its_menu_among_those_that_wait_and_a_completed_one_only_to_a_section()
    {
        UseLanguage("en");
        MyTaskRow second = RECENT.WaitingOnOthers[0] with { Task = new TaskRow(22, "Wait for light", WorkStatus.InProgress, 0) };
        AnswerMine(RECENT with { WaitingOnOthers = [RECENT.WaitingOnOthers[0], second], OpenFolds = [MyTaskFoldKind.WaitingOnOthers, MyTaskFoldKind.CompletedThisWeek] }, LATER);
        IRenderedComponent<MyTasksPage> page = Show();

        OpenMenu(page, "my-task-actions-22");
        Assert.True(page.Find("#my-task-actions-22-down").HasAttribute("disabled"));
        page.Find("#my-task-actions-22-up").Click();
        OpenMenu(page, "my-task-actions-31");
        Assert.True(page.Find("#my-task-actions-31-up").HasAttribute("disabled"));
        Assert.True(page.Find("#my-task-actions-31-down").HasAttribute("disabled"));
        page.Find("#my-task-actions-31-to-5").Click();

        Assert.Equal([(22L, null, 21L, false), (31L, 5L, null, true)], TaskMoves());
    }

    [Theory]
    [InlineData("en", "", "My order", "Sort by My order to reorder.", "Name", "Assignee", "Status", "Due date", "Created on")]
    [InlineData("ar", "", "ترتيبي", "رتّب حسب ترتيبي لإعادة الترتيب.", "الاسم", "المُسنَد إليه", "الحالة", "تاريخ الاستحقاق", "تاريخ الإنشاء")]
    [InlineData("en", "?view=board", "My order", null, "Name", "Assignee", "Status", "Due date", "Created on")]
    [InlineData("ar", "?view=board", "ترتيبي", null, "الاسم", "المُسنَد إليه", "الحالة", "تاريخ الاستحقاق", "تاريخ الإنشاء")]
    public void Sorting_by_Due_date_orders_each_group_turns_dragging_off_and_My_order_brings_the_own_order_back(string code, string layout, string myOrder, string? hint, params string[] others)
    {
        UseLanguage(code);
        AnswerMine(RECENT with { YourMove = [Due(11, null), Due(12, DUE.AddDays(3)), Due(13, DUE)] }, LATER with { YourMove = [Due(14, DUE.AddDays(5)), Due(15, DUE.AddDays(1))] });
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}{layout}");
        IRenderedComponent<MyTasksPage> page = Show();
        Assert.Equal([11L, 12, 13, 14, 15], Shown(page));
        Assert.True(_dragging.IsDragging);

        page.Find("#sort-menu").Click();
        Assert.Equal([myOrder, .. others], page.FindAll("#sort-panel button").Select(choice => choice.TextContent.Trim()));
        page.Find("#task-sort-DueDate").Click();

        page.WaitForAssertion(() => Assert.Equal([13L, 12, 11, 15, 14], Shown(page)));
        Assert.Contains("sort=", Navigation.Uri);
        Assert.False(_dragging.IsDragging);
        Assert.Empty(page.FindAll("[data-drag-handle], #sort-descending"));
        Assert.Equal(hint, page.FindAll("#reorder-hint").SingleOrDefault()?.TextContent);
        OpenMenu(page, "my-task-actions-12");
        Assert.True(page.Find("#my-task-actions-12-up").HasAttribute("disabled"));
        page.Find("#my-task-actions-12-to-5").Click();
        Assert.Equal([(12L, 5L, null, true)], TaskMoves());

        page.Find("#sort-menu").Click();
        page.Find("#task-sort-Position").Click();
        page.WaitForAssertion(() => Assert.Equal([11L, 12, 13, 14, 15], Shown(page)));
        Assert.True(_dragging.IsDragging);
    }

    [Theory]
    [InlineData("Name", new[] { 13L, 11, 12 })]
    [InlineData("Assignee", new[] { 11L, 13, 12 })]
    [InlineData("Status", new[] { 12L, 11, 13 })]
    [InlineData("CreatedAt", new[] { 12L, 13, 11 })]
    public void Name_assignee_status_and_created_date_order_my_tasks_too(string sort, long[] expected)
    {
        UseLanguage("en");
        AnswerMine(RECENT with
        {
            YourMove =
            [
                Made(new TaskRow(11, "Lip sync", WorkStatus.InProgress, 0, new PersonSummary(1, "Huda", "huda@alnoor.example")), 3),
                Made(new TaskRow(12, "Rig the tail", WorkStatus.ToDo, 0), 1),
                Made(new TaskRow(13, "Blocking", WorkStatus.InReview, 0, new PersonSummary(2, "Mona", "mona@alnoor.example")), 2),
            ],
        }, LATER with { YourMove = [] });
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}?sort={sort}");

        Assert.Equal(expected, Shown(Show()));

        static MyTaskRow Made(TaskRow task, int day) => new(task with { CreatedAt = new DateTimeOffset(2026, 12, day, 9, 0, 0, TimeSpan.Zero) }, null, true);
    }

    [Theory]
    [InlineData("en", "Your move", "Waiting on others")]
    [InlineData("ar", "دورك", "بانتظار الآخرين")]
    public void Your_move_and_Waiting_on_others_filter_by_who_must_act(string code, string yourMove, string waiting)
    {
        UseLanguage(code);
        IRenderedComponent<MyTasksPage> page = Show();
        Assert.Equal((yourMove, waiting), (page.Find("#quick-YourMove").TextContent.Trim(), page.Find("#quick-WaitingOnOthers").TextContent.Trim()));

        page.Find("#quick-YourMove").Click();
        page.WaitForAssertion(() => Assert.Equal(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.WaitingOnMe)), AskedLast()));
        page.Find("#quick-WaitingOnOthers").Click();
        page.WaitForAssertion(() => Assert.Equal(FilterAddress.Write(ReadyFilters.WaitingOnOthers()), AskedLast()));
    }

    [Theory]
    [InlineData("")]
    [InlineData("&view=board")]
    public void While_a_filter_is_on_groups_without_a_match_hide_and_folds_with_one_open_by_themselves(string layout)
    {
        UseLanguage("en");
        AnswerMine(RECENT with { YourMove = [], CompletedThisWeek = [], IsFolded = true }, LATER with { YourMove = [] }, OTHER);
        Navigation.NavigateTo(Filtered() + layout);

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Empty(page.FindAll("#my-section-5, #my-column-section-5"));
        Assert.Equal([21L, 16], Shown(page));
        Assert.Empty(page.FindAll("div[hidden], [data-drag-handle]"));
        Assert.False(_dragging.IsDragging);
        page.Find("[id$=waiting-recently-assigned-fold]").Click();
        Assert.Equal([16L], Shown(page));
        Assert.Empty(Server.Sent<IMyWorkService, FoldMyTasksForm>(service => service.SetFoldAsync(default!, default)));

        OpenMenu(page, "my-task-actions-16");
        page.Find("#my-task-actions-16-to-5").Click();
        Assert.Equal([(16L, 5L, null, true)], TaskMoves());
    }

    [Theory]
    [InlineData("")]
    [InlineData("&view=board")]
    public void While_a_filter_is_on_a_section_moves_from_its_menu_past_the_next_one_shown(string layout)
    {
        UseLanguage("en");
        AnswerMine(RECENT, LATER, LATER with { SectionId = 7, YourMove = [] }, OTHER);
        Navigation.NavigateTo(Filtered() + layout);
        IRenderedComponent<MyTasksPage> page = Show();

        OpenMenu(page, "my-section-actions-5");
        Assert.True(page.Find("#my-section-up-5").HasAttribute("disabled"));
        page.Find("#my-section-down-5").Click();
        OpenMenu(page, "my-section-actions-6");
        Assert.True(page.Find("#my-section-down-6").HasAttribute("disabled"));
        page.Find("#my-section-up-6").Click();

        Assert.Equal([(5L, 2), (6L, -2)], SectionMoves());
    }

    [Theory]
    [InlineData("en", "", "No task matches the filter, which hides the rest.", "Clear filter")]
    [InlineData("ar", "", "لا مهمة تطابق عامل التصفية، وهو يخفي بقية المهام.", "مسح التصفية")]
    [InlineData("en", "&view=board", "No task matches the filter, which hides the rest.", "Clear filter")]
    [InlineData("ar", "&view=board", "لا مهمة تطابق عامل التصفية، وهو يخفي بقية المهام.", "مسح التصفية")]
    public void An_empty_result_says_that_a_filter_hides_tasks_and_clears_it(string code, string layout, string words, string clear)
    {
        UseLanguage(code);
        AnswerMine(MyTaskLists.Group(), LATER with { YourMove = [] });
        Navigation.NavigateTo(Filtered() + layout);

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal($"{words} {clear}", page.Find("#nothing-matches").TextContent.Trim());
        Assert.Empty(page.FindAll(".task-section, .board-column"));
        page.Find("#clear-filter").Click();
        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".task-section, .board-column").Count));
        Assert.DoesNotContain("filter=", Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Sections shown", "All", "Recently assigned")]
    [InlineData("ar", "الأقسام المعروضة", "الكل", "المسندة حديثًا")]
    public async Task A_phone_shows_one_list_under_chips_that_pick_a_group_and_drags_nothing(string code, string label, string all, string recent)
    {
        UseLanguage(code);
        _document.IsPhone = true;
        AnswerMine(RECENT, LATER with { IsFolded = true });
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}?view=board");

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Empty(page.FindAll("#my-board, #view-board, [data-drag-handle]"));
        Assert.False(_dragging.IsDragging);
        Assert.Equal(label, page.Find("#my-groups").GetAttribute("aria-label"));
        Assert.Equal([all, recent, "\u2068Later\u2069"], page.FindAll("#my-groups input").Select(chip => chip.GetAttribute("aria-label")));
        Assert.Equal([11L, 12, 13], Shown(page));

        page.Find("#my-groups-section-5").Change("on");
        Assert.Equal([14L], Shown(page));
        Assert.Equal(["my-section-5"], page.FindAll(".task-section").Select(section => section.Id));
        OpenMenu(page, "my-task-actions-14");
        Assert.Equal("Light the set", page.Find("#my-task-actions-14-menu .sheet-menu-name").TextContent);

        page.Find("#my-groups-all").Change("on");
        Assert.Equal([11L, 12, 13], Shown(page));
        await page.InvokeAsync(() => _document.ResizeAsync(false));
        Assert.Single(page.FindAll("#my-board"));
        Assert.Empty(page.FindAll("#my-groups"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_phone_goes_back_to_all_groups_once_the_picked_one_is_removed()
    {
        UseLanguage("en");
        _document.IsPhone = true;
        AnswerMine(RECENT, LATER);
        IRenderedComponent<MyTasksPage> page = Show();
        page.Find("#my-groups-section-5").Change("on");
        OpenMenu(page, "my-section-actions-5");
        AnswerMine(RECENT);

        page.Find("#my-section-remove-5").Click();

        Assert.Equal([11L, 12, 13], Shown(page));
        Assert.Empty(page.FindAll("#my-groups"));
    }

    [Theory]
    [InlineData("en", "", "Today", "This week", "Later", "No due date")]
    [InlineData("ar", "?view=board", "اليوم", "هذا الأسبوع", "لاحقًا", "بدون تاريخ استحقاق")]
    public void Without_sections_of_ones_own_tasks_fall_into_groups_by_when_they_are_due(string code, string layout, string today, string thisWeek, string later, string noDueDate)
    {
        UseLanguage(code);
        AnswerMine(RECENT with { YourMove = [Due(11, null), Due(12, DUE.AddDays(30)), Due(13, DUE), Due(14, DUE.AddDays(-2)), Due(15, DUE.AddDays(-9))] });
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}{layout}");

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal([14L, 15, 13, 12, 11], Shown(page));
        Assert.Equal([today, thisWeek, later, noDueDate], page.FindAll(".section-title").Take(4).Select(heading => heading.FirstChild!.TextContent.Trim()));
        Assert.False(_dragging.IsDragging);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_group_by_due_date_folds_on_the_page_and_its_tasks_still_move_up_and_down()
    {
        UseLanguage("en");
        AnswerMine(RECENT with { YourMove = [Due(12, DUE), Due(11, null), Due(13, DUE)] });
        Server.Hold<IMyWorkService>(service => service.MoveAsync(default!, default));
        IRenderedComponent<MyTasksPage> page = Show();

        OpenMenu(page, "my-task-actions-13");
        page.Find("#my-task-actions-13-up").Click();
        page.Find("#my-due-NoDueDate-fold").Click();

        Assert.Equal([(13L, null, 12L, false)], TaskMoves());
        Assert.Equal([13L, 12], Shown(page));
        Assert.Empty(Server.CallsTo<IMyWorkService>(service => service.SetFoldAsync(default!, default)));
    }

    [Fact]
    public void Adding_the_first_section_brings_the_own_order_back()
    {
        UseLanguage("en");
        AnswerMine(RECENT with { YourMove = [Due(11, null), Due(13, DUE)] });
        IRenderedComponent<MyTasksPage> page = Show();
        Assert.Equal([13L, 11], Shown(page));

        AnswerMine(RECENT with { YourMove = [Due(11, null), Due(13, DUE)] }, LATER with { YourMove = [] });
        page.Find("#add-my-section-name").Change("Later");
        page.Find("#add-my-section-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([11L, 13], Shown(page)));
        Assert.True(_dragging.IsDragging);
    }

    [Theory]
    [InlineData("en", "", "Section \u2068Later\u2069 added. Your sections replace the due date groups. To see what is due first, sort by due date.")]
    [InlineData("ar", "?view=board", "أُضيف القسم \u2068Later\u2069. حلّت أقسامك محل مجموعات تاريخ الاستحقاق. لرؤية الأقرب استحقاقًا أولًا، رتّب حسب تاريخ الاستحقاق.")]
    public async Task Adding_the_first_section_tells_that_it_replaces_the_due_date_groups_which_undo_brings_back(string code, string layout, string words)
    {
        UseLanguage(code);
        MyTaskGroup recent = RECENT with { YourMove = [Due(11, null), Due(13, DUE)] };
        AnswerMine(recent);
        Server.Answer<IMyWorkService, long>(service => service.AddSectionAsync(default!, default), 5);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        Navigation.NavigateTo($"{MyTasksPage.ROUTE}{layout}");
        IRenderedComponent<MyTasksPage> page = Show();

        AnswerMine(recent, LATER with { YourMove = [] });
        await AddSectionAsync(page);

        message.WaitForAssertion(() => Assert.Contains(words, message.Markup));
        Assert.Equal([11L, 13], Shown(page));
        AnswerMine(recent);
        await message.Find("#undo-button").ClickAsync(new MouseEventArgs());
        Assert.Equal([5L], Server.Sent<IMyWorkService, long>(service => service.RemoveSectionAsync(default, default)));
        page.WaitForAssertion(() => Assert.Equal([13L, 11], Shown(page)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Adding_a_section_says_nothing_when_no_due_date_groups_go(bool hasSection)
    {
        UseLanguage("en");
        AnswerMine(hasSection ? [RECENT with { YourMove = [Due(13, DUE)] }, OTHER] : [RECENT]);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<MyTasksPage> page = Show();

        await AddSectionAsync(page);

        Assert.Single(Server.CallsTo<IMyWorkService>(service => service.AddSectionAsync(default!, default)));
        Assert.Empty(message.FindAll("#undo-message"));
    }

    [Theory]
    [InlineData("en", "Section \u2068Later\u2069 removed. Its tasks are back in the due date groups.")]
    [InlineData("ar", "أُزيل القسم \u2068Later\u2069. عادت مهامه إلى مجموعات تاريخ الاستحقاق.")]
    public async Task Removing_the_last_section_tells_that_its_tasks_are_back_in_the_due_date_groups(string code, string words)
    {
        UseLanguage(code);
        AnswerMine(RECENT, LATER with { YourMove = [Due(14, DUE)] });
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<MyTasksPage> page = Show();
        OpenMenu(page, "my-section-actions-5");
        AnswerMine(RECENT with { YourMove = [.. RECENT.YourMove, Due(14, DUE)] });

        await page.Find("#my-section-remove-5").ClickAsync(new MouseEventArgs());

        Assert.Contains(words, message.Markup);
        Assert.Single(page.FindAll("#my-due-ThisWeek"));
    }

    [Fact]
    public async Task Removing_one_of_several_sections_still_tells_that_its_tasks_are_in_Recently_assigned()
    {
        UseLanguage("en");
        AnswerMine(RECENT, LATER with { YourMove = [Due(14, DUE)] }, OTHER);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<MyTasksPage> page = Show();
        OpenMenu(page, "my-section-actions-5");

        await page.Find("#my-section-remove-5").ClickAsync(new MouseEventArgs());

        Assert.Contains("Its tasks are in Recently assigned.", message.Markup);
    }

    private static MyTaskRow Due(long id, DateOnly? due) => new(new TaskRow(id, $"Task {id}", WorkStatus.ToDo, 0) { DueDate = due }, null, true);

    private static string Filtered() => MyTasksPage.ROUTE.WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late)));

    private static async Task AddSectionAsync(IRenderedComponent<MyTasksPage> page)
    {
        await page.Find("#add-my-section-name").ChangeAsync(new ChangeEventArgs { Value = "Later" });
        await page.Find("#add-my-section-form").SubmitAsync();
    }

    private static void OpenMenu(IRenderedComponent<MyTasksPage> page, string id) => page.Find($"#{id}-button").Click();

    /// <summary>The ids of the tasks in sight, in the order they stand.</summary>
    private static IEnumerable<long> Shown(IRenderedComponent<MyTasksPage> page) =>
        page.FindAll("div:not([hidden]) > ul > li[id^=my-task-], article[id^=my-card-]").Select(task => long.Parse(task.Id!.Split('-')[^1], CultureInfo.InvariantCulture));

    private static string PlainText(IElement element) => element.TextContent.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal).Trim();

    private IEnumerable<(long TaskId, long? SectionId, long? BeforeTaskId, bool IsOnTop)> TaskMoves() =>
        Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default)).Select(form => (form.TaskId, form.SectionId, form.BeforeTaskId, form.IsOnTop));

    private IEnumerable<(long SectionId, int Places)> SectionMoves() =>
        Server.Sent<IMyWorkService, MoveMyTaskSectionForm>(service => service.MoveSectionAsync(default!, default)).Select(form => (form.SectionId, form.Places));

    private string? AskedLast() => FilterAddress.Write(Server.Sent<IMyWorkService, MyTasksQuery>(service => service.GetMyTasksAsync(default!, default))[^1].Where);

    private void AnswerMine(params MyTaskGroup[] groups) => Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks(groups));

    private IRenderedComponent<MyTasksPage> Show() => RenderSignedIn<MyTasksPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));
}
