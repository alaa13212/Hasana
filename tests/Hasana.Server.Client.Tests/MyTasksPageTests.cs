using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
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

    private static readonly MyTasks MINE = new([RECENT]);

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubBrowserStorage _storage = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public MyTasksPageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(DUE.AddDays(-2), new TimeOnly(9, 0), TimeSpan.Zero)));
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MINE);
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

        page.Find("#my-recently-assigned-fold").Click();
        page.Find("#my-section-5-fold").Click();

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

        page.Find("#filter-menu").Click();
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

        Assert.False(page.Find("#my-task-11 button").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("#my-task-12 button:not([disabled]):not([data-drag-handle])"));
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

    private static string PlainText(IElement element) => element.TextContent.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal).Trim();

    private void AnswerMine(params MyTaskGroup[] groups) => Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks(groups));

    private IRenderedComponent<MyTasksPage> Show() => RenderSignedIn<MyTasksPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));
}
