using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Drafts;
using Hasana.Application.Filtering;
using Hasana.Application.HomePages;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Drafts;
using Hasana.Domain.HomePages;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>How a person arranges the Widgets of their Home page, and what the Waiting on others and Drafts Widgets show.</summary>
public sealed class HomeWidgetScreenTests : LocalisedContextBase
{
    private const string MY_NUMBERS = "widget-mynumbers";
    private const string TEAM_NUMBERS = "widget-teamnumbers";
    private const string TODAY = "widget-todaystrip";
    private const string UP_NEXT = "widget-upnext";
    private const string WAITING = "widget-waitingonothers";
    private const string FINISHED_WORK = "widget-activitygrid";
    private const string DEADLINES = "widget-upcomingdeadlines";
    private const string PROJECTS = "widget-projects";
    private const string PRIVATE_NOTES = "widget-privatenotes";
    private const string DRAFTS = "widget-drafts";

    private static readonly DateTimeOffset NOW = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A Home page of the Widgets that list something, all at half width.</summary>
    private static readonly WidgetArrangement LISTS = WidgetArrangement.START.Sized(WidgetKind.TodayStrip, false).Without(WidgetKind.MyNumbers).Without(WidgetKind.TeamNumbers).Without(WidgetKind.PrivateNotes)
        .Without(WidgetKind.ActivityGrid).Without(WidgetKind.UpcomingDeadlines).Without(WidgetKind.Projects);

    private readonly StubBrowserDragging _dragging = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();
    private WidgetArrangement _stored = LISTS;

    public HomeWidgetScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(NOW));
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), () => _stored);
        Server.Answer<IHomePageService, MoveWidgetForm>(service => service.MoveWidgetAsync(default!, default), form => _stored = _stored.Moved(form.Kind, form.Before));
        Server.Answer<IHomePageService, SizeWidgetForm>(service => service.SizeWidgetAsync(default!, default), form => _stored = _stored.Sized(form.Kind, form.IsFullWidth));
        Server.Answer<IHomePageService, WidgetForm>(service => service.AddWidgetAsync(default!, default), form => _stored = _stored.Added(form.Kind));
        Server.Answer<IHomePageService, PutWidgetBackForm>(service => service.PutWidgetBackAsync(default!, default), form => _stored = _stored.PutBack(form.Kind, form.Earlier));
        Server.Answer<IHomePageService, UndoHomePageResetForm>(service => service.UndoResetAsync(default!, default), form => _stored = form.Earlier);
        Server.Answer<IHomePageService, WidgetForm, WidgetArrangement>(service => service.RemoveWidgetAsync(default!, default), form => Replace(_stored.Without(form.Kind)));
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.ResetAsync(default), () => Replace(WidgetArrangement.START));
    }

    [Theory]
    [InlineData("en", new[] { "Today", "My numbers", "Up next", "Waiting on others", "Upcoming deadlines", "Drafts", "Projects", "Team numbers", "Finished work", "Private notes" }, "More actions for \u2068Today\u2069")]
    [InlineData("ar", new[] { "اليوم", "أرقامي", "التالي", "بانتظار الآخرين", "المواعيد القادمة", "المسودات", "المشاريع", "أرقام الفريق", "العمل المنجز", "ملاحظات خاصة" }, "مزيد من الإجراءات على \u2068اليوم\u2069")]
    public void Home_starts_with_all_Widgets_but_Recent_activity_under_a_chip_for_each_and_the_wide_ones_at_full_width(string code, string[] names, string actions)
    {
        UseLanguage(code);
        _stored = WidgetArrangement.START;

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal([TODAY, MY_NUMBERS, UP_NEXT, WAITING, DEADLINES, DRAFTS, PROJECTS, TEAM_NUMBERS, FINISHED_WORK, PRIVATE_NOTES], Order(home));
        Assert.Equal(names, home.FindAll(".widget h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(names, home.FindAll("#widget-chips button").Select(chip => chip.TextContent.Trim()));
        Assert.Equal([TODAY, MY_NUMBERS, PROJECTS, TEAM_NUMBERS, FINISHED_WORK, PRIVATE_NOTES], Wide(home));
        Assert.Equal(actions, home.Find($"#{TODAY}-actions-button").GetAttribute("aria-label"));
        AssertFitsAPhone(home);

        home.Find($"#{WAITING}-chip").Click();

        Assert.Equal([WAITING], _elements.ScrolledInto);
    }

    [Theory]
    [InlineData("en", "ArrowLeft", "ArrowRight")]
    [InlineData("ar", "ArrowRight", "ArrowLeft")]
    public void The_arrow_keys_on_a_handle_move_its_Widget_the_way_it_is_read_and_keep_the_handle_focused(string code, string earlier, string later)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = Render<Home>();

        Handle(home, WAITING).KeyDown(earlier);
        Assert.Equal([TODAY, WAITING, UP_NEXT, DRAFTS], Order(home));
        Handle(home, WAITING).KeyDown("ArrowUp");
        Assert.Equal([WAITING, TODAY, UP_NEXT, DRAFTS], Order(home));
        Handle(home, WAITING).KeyDown("ArrowUp");
        Handle(home, WAITING).KeyDown(later);
        Handle(home, WAITING).KeyDown("ArrowDown");
        Handle(home, WAITING).KeyDown("ArrowDown");
        Handle(home, WAITING).KeyDown("ArrowDown");
        Handle(home, WAITING).KeyDown("a");

        Assert.Equal([TODAY, UP_NEXT, DRAFTS, WAITING], Order(home));
        Assert.Equal(Order(home), _stored.Places.Select(place => WidgetGrid.IdOf(place.Kind)));
        Assert.Equal(5, Server.CallsTo<IHomePageService>(service => service.MoveWidgetAsync(default!, default)).Count);
        Assert.Equal($"{WAITING}-handle", _elements.Focused[^1]);
    }

    [Fact]
    public async Task Quick_arrow_presses_find_the_handle_focused_before_the_server_answers()
    {
        IRenderedComponent<Home> home = Render<Home>();
        TaskCompletionSource<object?> held = Server.Hold<IHomePageService>(service => service.MoveWidgetAsync(default!, default));

        Task first = Handle(home, DRAFTS).KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });
        home.WaitForAssertion(() => Assert.Equal([$"{DRAFTS}-handle"], _elements.Focused));
        Assert.Equal([TODAY, UP_NEXT, DRAFTS, WAITING], Order(home));
        Task second = Handle(home, DRAFTS).KeyDownAsync(new KeyboardEventArgs { Key = "ArrowUp" });
        home.WaitForAssertion(() => Assert.Equal([$"{DRAFTS}-handle", $"{DRAFTS}-handle"], _elements.Focused));

        Assert.Equal([TODAY, DRAFTS, UP_NEXT, WAITING], Order(home));
        Assert.Single(Server.CallsTo<IHomePageService>(service => service.MoveWidgetAsync(default!, default)));
        _stored = _stored.Moved(WidgetKind.Drafts, WidgetKind.UpNext);
        held.SetResult(null);
        await Task.WhenAll(first, second);
        Assert.Equal([TODAY, DRAFTS, UP_NEXT, WAITING], Order(home));
    }

    [Fact]
    public void What_Today_and_Up_next_list_is_read_only_while_Home_has_one_of_them()
    {
        _stored = _stored.Without(WidgetKind.TodayStrip).Without(WidgetKind.UpNext);
        AnswerWaiting(1, Waiting(7, TimeSpan.FromHours(2)));
        IRenderedComponent<Home> home = Render<Home>();
        home.Find("#waiting-list-check-7").Click();

        Assert.Empty(Server.CallsTo<IMyWorkService>(service => service.GetTodayAsync(default)));

        home.Find("#add-widget").Click();
        home.Find("#add-widget-upnext").Click();
        Assert.Single(Server.CallsTo<IMyWorkService>(service => service.GetTodayAsync(default)));
        OpenMenu(home, UP_NEXT);
        home.Find($"#{UP_NEXT}-remove").Click();
        home.Find("#waiting-list-check-7").Click();

        Assert.Single(Server.CallsTo<IMyWorkService>(service => service.GetTodayAsync(default)));
    }

    [Fact]
    public async Task A_dropped_Widget_stands_in_its_new_place_before_the_server_answers_and_quick_changes_are_sent_in_order()
    {
        IRenderedComponent<Home> home = Render<Home>();
        TaskCompletionSource<object?> held = Server.Hold<IHomePageService>(service => service.MoveWidgetAsync(default!, default));

        Task first = home.InvokeAsync(() => _dragging.DropWidgetAsync(new WidgetDrop(WidgetKind.Drafts, WidgetKind.TodayStrip)));
        home.WaitForAssertion(() => Assert.Equal([DRAFTS, TODAY, UP_NEXT, WAITING], Order(home)));
        Task second = home.InvokeAsync(() => _dragging.DropWidgetAsync(new WidgetDrop(WidgetKind.TodayStrip, null)));
        home.WaitForAssertion(() => Assert.Equal([DRAFTS, UP_NEXT, WAITING, TODAY], Order(home)));
        await home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.MyWork, 1)));

        MoveWidgetForm sent = Assert.Single(Server.Sent<IHomePageService, MoveWidgetForm>(service => service.MoveWidgetAsync(default!, default)));
        Assert.Equal((WidgetKind.Drafts, WidgetKind.TodayStrip), (sent.Kind, sent.Before!.Value));
        _stored = _stored.Moved(WidgetKind.Drafts, WidgetKind.TodayStrip).Moved(WidgetKind.TodayStrip, null);
        held.SetResult(null);
        await Task.WhenAll(first, second);

        Assert.Equal(2, Server.CallsTo<IHomePageService>(service => service.MoveWidgetAsync(default!, default)).Count);
        Assert.Equal([DRAFTS, UP_NEXT, WAITING, TODAY], Order(home));
    }

    [Theory]
    [InlineData("en", "Half width", "Full width", "Move up", "Move down", "Remove from Home")]
    [InlineData("ar", "نصف العرض", "العرض الكامل", "نقل لأعلى", "نقل لأسفل", "إزالة من الرئيسية")]
    public void The_menu_of_a_Widget_sets_its_width_and_moves_it(string code, params string[] actions)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = Render<Home>();

        OpenMenu(home, TODAY);
        Assert.Equal(actions, home.FindAll($"#{TODAY}-actions-menu button").Select(button => button.TextContent.Trim()));
        Assert.Equal("true", home.Find($"#{TODAY}-half").GetAttribute("aria-pressed"));
        Assert.True(home.Find($"#{TODAY}-up").HasAttribute("disabled"));
        home.Find($"#{TODAY}-full").Click();

        Assert.Equal([new WidgetPlace(WidgetKind.TodayStrip, true)], _stored.Places.Where(place => place.IsFullWidth));
        Assert.Equal([TODAY, DRAFTS], Wide(home));

        OpenMenu(home, TODAY);
        home.Find($"#{TODAY}-down").Click();

        Assert.Equal([UP_NEXT, TODAY, WAITING, DRAFTS], Order(home));
        Assert.Equal([UP_NEXT, TODAY], Wide(home));
        AssertFitsAPhone(home);
    }

    [Theory]
    [InlineData("en", "\u2068Up next\u2069 removed from Home", "Undo")]
    [InlineData("ar", "أُزيلت \u2068التالي\u2069 من الرئيسية", "تراجع")]
    public void Removing_a_Widget_asks_nothing_and_Undo_brings_it_back_as_it_was(string code, string words, string undo)
    {
        UseLanguage(code);
        _stored = _stored.Sized(WidgetKind.UpNext, true);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<Home> home = Render<Home>();

        OpenMenu(home, UP_NEXT);
        home.Find($"#{UP_NEXT}-remove").Click();

        Assert.Equal([TODAY, WAITING, DRAFTS], Order(home));
        Assert.Equal($"{WAITING}-handle", _elements.Focused[^1]);
        message.WaitForAssertion(() => Assert.Contains(words, message.Find("#undo-message [role=status]").TextContent));
        Assert.Equal(undo, message.Find("#undo-button").TextContent.Trim());

        message.Find("#undo-button").Click();

        home.WaitForAssertion(() => Assert.Equal([TODAY, UP_NEXT, WAITING, DRAFTS], Order(home)));
        Assert.Contains(UP_NEXT, Wide(home));
        Assert.Empty(message.FindAll("#undo-message"));
    }

    [Theory]
    [InlineData("en", "Home is back to how it began", "Your Home was changed after the reset, so it can no longer be undone.")]
    [InlineData("ar", "عادت الرئيسية إلى ترتيبها الأول", "تغيّرت الرئيسية بعد إعادة الضبط، فلم يعد التراجع عنها ممكنًا.")]
    public void Reset_gives_back_the_start_and_Undo_the_arrangement_unless_it_was_changed_since(string code, string words, string refused)
    {
        UseLanguage(code);
        _stored = _stored.Without(WidgetKind.TodayStrip).Moved(WidgetKind.Drafts, WidgetKind.UpNext);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<Home> home = Render<Home>();

        Reset(home);

        Assert.Equal([TODAY, MY_NUMBERS, UP_NEXT, WAITING, DEADLINES, DRAFTS, PROJECTS, TEAM_NUMBERS, FINISHED_WORK, PRIVATE_NOTES], Order(home));
        message.WaitForAssertion(() => Assert.Contains(words, message.Markup));

        message.Find("#undo-button").Click();

        home.WaitForAssertion(() => Assert.Equal([DRAFTS, UP_NEXT, WAITING], Order(home)));

        Server.Refuse<IHomePageService>(service => service.UndoResetAsync(default!, default), Refusal.HomePageChangedSince);
        Reset(home);
        message.WaitForAssertion(() => Assert.NotEmpty(message.FindAll("#undo-button")));
        message.Find("#undo-button").Click();

        Assert.Contains(refused, message.Find("#undo-message").TextContent);
        Assert.Equal([TODAY, MY_NUMBERS, UP_NEXT, WAITING, DEADLINES, DRAFTS, PROJECTS, TEAM_NUMBERS, FINISHED_WORK, PRIVATE_NOTES], Order(home));
    }

    [Fact]
    public void A_second_Reset_does_nothing_and_leaves_the_first_its_Undo()
    {
        _stored = _stored.Without(WidgetKind.TodayStrip);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        IRenderedComponent<Home> home = Render<Home>();
        Reset(home);

        Reset(home);

        Assert.Single(Server.CallsTo<IHomePageService>(service => service.ResetAsync(default)));
        Assert.Equal("home-actions-button", _elements.Focused[^1]);
        message.Find("#undo-button").Click();
        home.WaitForAssertion(() => Assert.Equal([UP_NEXT, WAITING, DRAFTS], Order(home)));
    }

    [Theory]
    [InlineData("en", "Add widget", "Add \u2068Drafts\u2069", "What you wrote and have not sent yet", "Every widget is on your Home.")]
    [InlineData("ar", "إضافة أداة", "إضافة \u2068المسودات\u2069", "ما كتبته ولم ترسله بعد", "كل الأدوات موجودة في الرئيسية.")]
    public void Add_widget_lists_what_Home_is_without_and_puts_it_last(string code, string title, string add, string about, string none)
    {
        UseLanguage(code);
        _stored = WidgetArrangement.START.Added(WidgetKind.RecentActivity).Without(WidgetKind.TodayStrip).Without(WidgetKind.Drafts);
        IRenderedComponent<Home> home = Render<Home>();
        Assert.Equal(title, home.Find("#add-widget").TextContent.Trim());

        home.Find("#add-widget").Click();

        Assert.Contains("pane-sheet", home.Find("#add-widget-pane").ClassList);
        Assert.Equal(["missing-widget-todaystrip", "missing-widget-drafts"], home.FindAll("#missing-widgets > li").Select(item => item.Id));
        Assert.Contains(about, home.Find("#missing-widget-drafts").TextContent);
        Assert.Equal(add, home.Find("#add-widget-drafts").GetAttribute("aria-label"));
        AssertFitsAPhone(home);

        home.Find("#add-widget-drafts").Click();

        Assert.Equal([MY_NUMBERS, UP_NEXT, WAITING, DEADLINES, PROJECTS, TEAM_NUMBERS, FINISHED_WORK, PRIVATE_NOTES, "widget-recentactivity", DRAFTS], Order(home));
        Assert.Contains("is-marked", home.Find($"#{DRAFTS}").ClassList);
        Assert.Equal([DRAFTS], _elements.ScrolledInto);

        home.Find("#add-widget-todaystrip").Click();

        Assert.Contains(none, home.Find("#add-widget-pane").TextContent);

        home.Find("#add-widget-close").Click();

        Assert.Empty(home.FindAll("#add-widget-pane"));
        Assert.Equal("add-widget", _elements.Focused[^1]);
    }

    [Fact]
    public void Adding_a_Widget_and_an_open_task_take_each_other_s_place_beside_Home()
    {
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(Home.PathOf(DefaultServerAnswers.SETUP_TASK));
        IRenderedComponent<Home> home = Render<Home>();
        Assert.NotEmpty(home.FindAll("#task-pane"));

        home.Find("#add-widget").Click();

        home.WaitForAssertion(() => Assert.Empty(home.FindAll("#task-pane")));
        Assert.NotEmpty(home.FindAll("#add-widget-pane"));

        navigation.NavigateTo(Home.PathOf(DefaultServerAnswers.SETUP_TASK));

        home.WaitForAssertion(() => Assert.NotEmpty(home.FindAll("#task-pane")));
        Assert.Empty(home.FindAll("#add-widget-pane"));
    }

    [Theory]
    [InlineData("en", "Your Home has no widgets. Add widget brings one back.")]
    [InlineData("ar", "لا توجد أدوات في الرئيسية. أعد ما تريده من «إضافة أداة».")]
    public void A_Home_without_Widgets_says_so(string code, string words)
    {
        UseLanguage(code);
        _stored = new WidgetArrangement([], true);

        Assert.Equal(words, Render<Home>().Find("#no-widgets").TextContent);
    }

    [Fact]
    public async Task What_another_tab_arranges_shows_here_and_a_change_it_outdated_is_refused()
    {
        IRenderedComponent<Home> home = RenderSignedIn<Home>(DefaultServerAnswers.ADMIN);
        _stored = _stored.Without(WidgetKind.UpNext);

        await home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.HomePage, DefaultServerAnswers.ADMIN.Id)));

        home.WaitForAssertion(() => Assert.Equal([TODAY, WAITING, DRAFTS], Order(home)));

        Server.Refuse<IHomePageService>(service => service.MoveWidgetAsync(default!, default), Refusal.WidgetNotOnHomePage);
        _stored = _stored.Without(WidgetKind.Drafts);
        Handle(home, DRAFTS).KeyDown("ArrowUp");

        Assert.Equal([TODAY, WAITING], Order(home));
        Assert.Contains("That widget is no longer on your Home.", home.Find("[role=alert]").TextContent);
    }

    [Theory]
    [InlineData("en", "Waiting on ", "3 days", "5 h", "Show all 12")]
    [InlineData("ar", "بانتظار ", "3 أيام", "5 ساعات", "عرض الكل (12)")]
    public void Waiting_on_others_lists_on_whom_and_for_how_long_and_links_to_the_rest(string code, string on, string days, string hours, string all)
    {
        UseLanguage(code);
        AnswerWaiting(12, Enumerable.Range(1, 10).Select(id => Waiting(id, id == 1 ? TimeSpan.FromHours(75) : TimeSpan.FromMinutes(330))).ToArray());
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default), [new DraftSummary(DraftPlace.OfComment(1), "Task 1", "Words", 0, NOW) { TaskId = 1 }]);

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(["waiting-task-1", "waiting-task-2", "waiting-task-3", "waiting-task-4", "waiting-task-5"], home.FindAll("#waiting-list > li").Select(item => item.Id));
        Assert.Contains(on, home.Find("#waiting-task-1 .waits-on").TextContent);
        Assert.Contains("Sara Nasser", home.Find("#waiting-task-1 .waits-on").TextContent);
        Assert.Equal(days, home.Find("#waiting-task-1 .due-when").TextContent);
        Assert.Equal(hours, home.Find("#waiting-task-2 .due-when").TextContent);
        Assert.Equal(all, home.Find("#waiting-all").TextContent);
        SearchQuery rest = SearchAddress.Read(new Uri(new Uri("http://localhost"), home.Find("#waiting-all").GetAttribute("href")).Query);
        Assert.Equal([FilterField.Assignee, FilterField.WhoMustAct, FilterField.CompletedOn], rest.Where!.Conditions.Select(condition => condition.Field));
        AssertFitsAPhone(home);

        OpenMenu(home, WAITING);
        home.Find($"#{WAITING}-full").Click();

        Assert.Equal(10, home.FindAll("#waiting-list > li").Count);
    }

    [Fact]
    public async Task A_waiting_task_is_completed_from_its_row_and_opens_beside_Home()
    {
        WaitingTask waiting = Waiting(7, TimeSpan.FromHours(2));
        AnswerWaiting(1, waiting with { Row = waiting.Row with { Task = waiting.Row.Task with { Status = WorkStatus.InProgress } } });
        IRenderedComponent<Home> home = Render<Home>();
        Assert.Equal(Home.PathOf(7), home.Find("#waiting-task-7-open").GetAttribute("href"));
        AnswerWaiting(0);

        await home.Find("#waiting-list-check-7").ClickAsync(new MouseEventArgs());

        home.WaitForAssertion(() => Assert.Empty(home.FindAll("#waiting-task-7")));
        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((7, WorkStatus.Done), (sent.TaskId, sent.Status));
    }

    [Fact]
    public async Task A_waiting_task_ticked_leaves_before_the_server_answers_and_comes_back_when_it_is_refused()
    {
        WaitingTask waiting = Waiting(7, TimeSpan.FromHours(2));
        AnswerWaiting(1, waiting with { Row = waiting.Row with { Task = waiting.Row.Task with { Status = WorkStatus.InProgress } } });
        TaskCompletionSource<StatusChangeResult> completing = Server.Hold<ITaskService, StatusChangeResult>(service => service.SetStatusAsync(default!, default));
        IRenderedComponent<Home> home = Render<Home>();

        Task ticking = home.Find("#waiting-list-check-7").ClickAsync(new MouseEventArgs());

        home.WaitForAssertion(() => Assert.Empty(home.FindAll("#waiting-task-7")));
        completing.SetException(new RefusedException(Refusal.UnknownTask));
        await ticking;
        home.WaitForAssertion(() => Assert.Single(home.FindAll("#waiting-task-7")));
        Assert.NotEmpty(home.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en", "Nothing is late or due today.", "Nothing waits on others.", "No drafts.")]
    [InlineData("ar", "لا شيء متأخر أو مستحق اليوم.", "لا شيء بانتظار الآخرين.", "لا توجد مسودات.")]
    public void An_empty_Widget_says_so(string code, string today, string waiting, string drafts)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = Render<Home>();

        Assert.StartsWith(today, home.Find("#today .empty-line").TextContent, StringComparison.Ordinal);
        Assert.StartsWith(waiting, home.Find("#waiting .empty-line").TextContent, StringComparison.Ordinal);
        Assert.StartsWith(drafts, home.Find("#drafts .empty-line").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_half_beside_a_full_one_stays_side_by_side_and_the_order_and_what_is_stored_stay()
    {
        AnswerWaiting(1, Waiting(7, TimeSpan.FromHours(2)));
        WidgetArrangement stored = _stored;

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Empty(Wide(home));
        Assert.Equal(["today", "up-next", "drafts"], home.FindAll(".widget > .is-quiet").Select(widget => widget.Id));
        Assert.Equal([TODAY, UP_NEXT, WAITING, DRAFTS], Order(home));
        Assert.Same(stored, _stored);
        Assert.Empty(Server.CallsTo<IHomePageService>(service => service.SizeWidgetAsync(default!, default)));
    }

    [Fact]
    public void Two_empty_halves_share_a_row()
    {
        IRenderedComponent<Home> home = Render<Home>();

        Assert.Empty(Wide(home));
    }

    [Fact]
    public void Drafts_shows_five_at_half_and_the_rest_on_asking()
    {
        AnswerWaiting(1, Waiting(9, TimeSpan.FromHours(2)));
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
            Enumerable.Range(1, 7).Select(id => new DraftSummary(DraftPlace.OfComment(id), $"Task {id}", "Words", 0, NOW) { TaskId = id }).ToList());
        IRenderedComponent<Home> home = Render<Home>();
        Assert.Equal(5, home.FindAll("#draft-list > li").Count);

        home.Find("#drafts-all").Click();

        Assert.Equal(7, home.FindAll("#draft-list > li").Count);
        Assert.Equal("draft-Comment-6-open", _elements.Focused[^1]);
    }

    [Theory]
    [InlineData("en", "Form", "Closed, so it can’t be sent now")]
    [InlineData("ar", "نموذج", "مغلق، فلا يمكن إرساله الآن")]
    public void Drafts_of_forms_are_listed_with_the_others_and_open_the_form(string code, string form, string closed)
    {
        UseLanguage(code);
        Guid key = Guid.NewGuid();
        Server.Answer<IDraftService, IReadOnlyList<DraftSummary>>(service => service.GetMyDraftsAsync(default),
        [
            new DraftSummary(DraftPlace.OfForm(71), "Banner request", "A banner", 2, NOW) { Form = new DraftedForm(71, key, "Banner request", IsOpen: true) },
            new DraftSummary(DraftPlace.OfComment(71), "Logo", "Words", 0, NOW) { TaskId = 71 },
            new DraftSummary(DraftPlace.OfForm(72), "Video request", string.Empty, 0, NOW) { Form = new DraftedForm(72, Guid.NewGuid(), "Video request", IsOpen: false) },
        ]);
        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal((("Banner request", $"/forms/{key}")), (home.Find("#draft-Form-71-open").TextContent.Trim(), home.Find("#draft-Form-71-open").GetAttribute("href")));
        Assert.Contains(form, home.Find("#draft-Form-71").TextContent);
        Assert.DoesNotContain(closed, home.Find("#draft-Form-71").TextContent);
        Assert.Contains(closed, home.Find("#draft-Form-72").TextContent);
        Assert.Equal("Logo", home.Find("#draft-Comment-71-open").TextContent.Trim());
        home.Find("#discard-Form-71-dialog .btn-error, #discard-Form-71-confirm").Click();
        Assert.Equal([DraftPlace.OfForm(71)], Server.Sent<IDraftService, DraftPlace>(service => service.DiscardDraftAsync(default, default)));
    }

    private static List<string?> Order(IRenderedComponent<Home> home) => home.FindAll(".widget").Select(widget => widget.Id).ToList();

    private static List<string?> Wide(IRenderedComponent<Home> home) => home.FindAll(".widget.is-wide").Select(widget => widget.Id).ToList();

    private static IElement Handle(IRenderedComponent<Home> home, string widget) => home.Find($"#{widget}-handle");

    private static void OpenMenu(IRenderedComponent<Home> home, string widget) => home.Find($"#{widget}-actions-button").Click();

    private static void Reset(IRenderedComponent<Home> home)
    {
        home.Find("#home-actions-button").Click();
        home.Find("#home-reset").Click();
    }

    private static WaitingTask Waiting(long id, TimeSpan ago) =>
        new(new MyTaskRow(new TaskRow(id, $"Task {id}", WorkStatus.InReview, 0), 1, true) { WaitsOn = [new WaitedOn("Sara Nasser")] }, NOW - ago);

    private void AnswerWaiting(int count, params WaitingTask[] tasks) =>
        Server.Answer<IMyWorkService, WaitingTasks>(service => service.GetWaitingTasksAsync(default!, default), new WaitingTasks(count, tasks));

    /// <summary>Stores <paramref name="next" /> and returns what it replaced, as the server does.</summary>
    private WidgetArrangement Replace(WidgetArrangement next)
    {
        WidgetArrangement earlier = _stored;
        _stored = next;
        return earlier;
    }
}
