using Bunit;
using Bunit.TestDoubles;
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

    private static readonly MyTasks MINE = new(
        [
            new MyTaskRow(new TaskRow(11, "Rig the cape", WorkStatus.ToDo, 0), null, true, true),
            new MyTaskRow(new TaskRow(12, "Judge the walk", WorkStatus.InProgress, 0), null, false) { Owed = [new OwedOfKind(OwedKind.Review, 1, DUE), new OwedOfKind(OwedKind.Decision, 2, DUE.AddDays(4))] },
            new MyTaskRow(new TaskRow(13, "Pick a palette", WorkStatus.ToDo, 0), null, true),
        ],
        [new MyTaskRow(new TaskRow(21, "Wait for sound", WorkStatus.InProgress, 0), null, true)],
        [new MyTaskRow(new TaskRow(31, "Block the shot", WorkStatus.Done, 0), null, true)]);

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
    [InlineData("en", "My tasks", "Your move", "Waiting on others", "Completed this week", "Back to you")]
    [InlineData("ar", "مهامي", "دورك", "بانتظار الآخرين", "المكتمل هذا الأسبوع", "عادت إليك")]
    public void My_tasks_groups_by_who_must_act_with_waiting_folded(string code, string title, string yourMove, string waiting, string completed, string back)
    {
        UseLanguage(code);

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(yourMove, page.Find("#your-move h2").TextContent.Trim());
        Assert.Equal(waiting, page.Find("#waiting-on-others h2").TextContent.Trim());
        Assert.Equal("1", page.Find("#waiting-on-others .section-count").TextContent);
        Assert.Equal("false", page.Find("#waiting-on-others-fold").GetAttribute("aria-expanded"));
        Assert.True(page.Find("div:has(> #waiting-tasks)").HasAttribute("hidden"));
        Assert.Equal(completed, page.Find("#completed-this-week h2").TextContent.Trim());
        Assert.Equal(["my-task-11", "my-task-12", "my-task-13"], page.FindAll("#your-move-tasks > li").Select(item => item.Id));
        Assert.Equal(["my-task-21"], page.FindAll("#waiting-tasks > li").Select(item => item.Id));
        Assert.Equal(["my-task-31"], page.FindAll("#completed-tasks > li").Select(item => item.Id));
        Assert.Equal(back, page.Find("#my-task-11 .back-mark").TextContent);
        Assert.Single(page.FindAll(".back-mark"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "", "#my-task-12", "Review due Thursday", "2 · Answer by Monday", "2 decisions you owe")]
    [InlineData("ar", "", "#my-task-12", "المراجعة مطلوبة بحلول الخميس", "2 · الرد بحلول الاثنين", "قراران مطلوبان منك")]
    [InlineData("en", "?view=board", "#my-card-12", "Review due Thursday", "2 · Answer by Monday", "2 decisions you owe")]
    [InlineData("ar", "?view=board", "#my-card-12", "المراجعة مطلوبة بحلول الخميس", "2 · الرد بحلول الاثنين", "قراران مطلوبان منك")]
    public void A_task_names_the_review_and_the_decisions_owed_on_it_each_with_its_date(string code, string layout, string row, string review, string decisions, string inFull)
    {
        UseLanguage(code);
        Navigation.NavigateTo($"/my-tasks{layout}");

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal([review, decisions], page.FindAll($"{row} .owed-mark").Select(mark => mark.TextContent.Replace("\u200f", string.Empty, StringComparison.Ordinal).Trim()));
        Assert.Contains(DUE.ToShortDate(), page.Find($"{row} .owed-mark").GetAttribute("title"));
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
            MINE with { YourMove = [MINE.YourMove[0] with { ProjectId = 1, ProjectName = "Spring release" }, MINE.YourMove[1]] });

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal([name, project, due, status], page.FindAll(".task-table-head > *").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("Spring release", page.Find("#my-task-11 .task-cell-lead").TextContent.Trim());
        Assert.Empty(page.Find("#my-task-12 .task-cell-lead").TextContent.Trim());
    }

    [Fact]
    public void A_group_unfolded_or_folded_stays_so_the_next_time_the_page_opens()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();

        page.Find("#waiting-on-others-fold").Click();
        page.Find("#your-move-fold").Click();

        Assert.All([page, Show()], shown =>
        {
            Assert.False(shown.Find("div:has(> #waiting-tasks)").HasAttribute("hidden"));
            Assert.True(shown.Find("div:has(> #your-move-tasks)").HasAttribute("hidden"));
        });
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Empty_groups_say_so(string code)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([], [], []));

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(2, page.FindAll("p.text-muted").Count);
        Assert.Single(page.FindAll("#your-move-tasks > li.list-empty"));
        Assert.True(_dragging.IsDragging);
    }

    [Fact]
    public async Task Dragging_a_task_into_a_section_of_ones_own_sends_the_section_and_the_task_it_goes_before()
    {
        UseLanguage("en");
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MINE with
        {
            Sections = [new MyTaskSectionView(5, "Later", [new MyTaskRow(new TaskRow(14, "Light the set", WorkStatus.ToDo, 0), null, true)])],
        });
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal("Later", page.Find("#my-section-5 h2").TextContent.Trim());
        Assert.Equal("5", page.Find("#my-section-tasks-5").GetAttribute("data-section-id"));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, 5, 1)));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(13, 5, 2)));

        Assert.Equal([(11L, (long?)5, (long?)14), (13L, 5, null)],
            Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default)).Select(form => (form.TaskId, form.SectionId, form.BeforeTaskId)));
    }

    [Fact]
    public void An_empty_section_of_ones_own_still_takes_dropped_tasks_and_can_be_removed()
    {
        UseLanguage("en");
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MINE with { Sections = [new MyTaskSectionView(5, "Later", [])] });
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal("Drag tasks here to keep them in this section", page.Find("#my-section-tasks-5 > li.list-empty").TextContent.Trim());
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

    [Fact]
    public void The_board_shows_a_column_per_group_and_only_ones_own_groups_take_drops()
    {
        UseLanguage("en");
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MINE with { Sections = [new MyTaskSectionView(5, "Later", [])] });
        Navigation.NavigateTo("/my-tasks?view=board");
        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(["my-column-your-move", "my-column-section-5", "my-column-waiting", "my-column-completed"], page.FindAll(".board-column").Select(column => column.Id));
        Assert.Equal(["my-column-cards-your-move", "my-column-cards-section-5"], page.FindAll("[data-drop-list]").Select(list => list.Id));
        Assert.Equal(["my-card-11", "my-card-12", "my-card-13"], page.FindAll("#my-column-cards-your-move > article").Select(card => card.Id));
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
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([], [], []));

        await page.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(new LiveItem(LiveItemKind.MyWork, ME)));

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#your-move-tasks > li[data-drag-id]")));
    }

    private IRenderedComponent<MyTasksPage> Show() => RenderSignedIn<MyTasksPage>(new SignedInPerson(ME, "Huda", IsWorkspaceAdmin: false));
}
