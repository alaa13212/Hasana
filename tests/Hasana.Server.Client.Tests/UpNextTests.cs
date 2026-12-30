using AngleSharp.Dom;
using Bunit;
using Hasana.Application.HomePages;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.HomePages;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class UpNextTests : LocalisedContextBase
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();

    private List<string> FocusedLines => _elements.Focused.Where(id => id.EndsWith("-open", StringComparison.Ordinal)).ToList();

    public UpNextTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("en", "Up next", "Review you owe", "Tomorrow", "Thursday", "Your task")]
    [InlineData("ar", "التالي", "مراجعة مطلوبة منك", "غدًا", "الخميس", "مهمتك")]
    public void What_waits_after_today_is_listed_the_soonest_first(string code, string title, string review, string reviewDue, string decisionDue, string own)
    {
        UseLanguage(code);
        AnswerMine(Assigned(14, null), Assigned(13, TODAY.AddDays(20)), Owed(12, OwedKind.Decision), Owed(11, OwedKind.Review));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(title, home.Find("#up-next h2").TextContent.Trim());
        Assert.Equal(["next-review-11", "next-decision-12", "next-task-13", "next-task-14"], RowIds(home));
        Assert.Contains(review, home.Find("#next-review-11").TextContent);
        Assert.Equal(reviewDue, home.Find("#next-review-11 .due-when").TextContent);
        Assert.Equal(decisionDue, home.Find("#next-decision-12 .due-when").TextContent);
        Assert.Contains(own, home.Find("#next-task-14").TextContent);
        Assert.Empty(home.FindAll("#next-task-14 .due-when"));
        Assert.Equal(Home.PathOf(11), home.Find("#next-review-11 a").GetAttribute("href"));
        AssertFitsAPhone(home);
    }

    [Fact]
    public void Tasks_with_no_date_follow_the_order_of_My_Tasks_across_its_groups()
    {
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks(
        [
            MyTaskLists.Group(Assigned(14, null), Assigned(11, null)),
            MyTaskLists.Group(Assigned(13, null)) with { SectionId = 5, Name = "Later" },
            MyTaskLists.Group(Assigned(12, null)) with { SectionId = 6, Name = "Someday" },
        ]));

        Assert.Equal(["next-task-14", "next-task-11", "next-task-13", "next-task-12"], RowIds(Render<Home>()));
    }

    [Fact]
    public void A_task_s_range_is_written_as_in_other_rows_and_a_paused_one_shows_no_dates()
    {
        MyTaskRow ranged = Assigned(13, TODAY.AddDays(20));
        MyTaskRow paused = Assigned(14, TODAY.AddDays(21));
        AnswerMine(ranged with { Task = ranged.Task with { StartDate = TODAY.AddDays(12) } }, paused with { Task = paused.Task with { StartDate = TODAY, IsPaused = true } });

        IRenderedComponent<Home> home = Render<Home>();

        IElement dates = home.Find("#next-task-13 .due-when");
        Assert.Equal("20 – 28 Dec", dates.TextContent);
        Assert.Equal("Start date: 20 Dec\nDue \u206828 Dec\u2069", dates.GetAttribute("title"));
        Assert.Empty(home.FindAll("#next-task-14 .due-when"));
    }

    [Fact]
    public void What_the_Today_strip_shows_is_not_listed_again()
    {
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView(
            [new TodayTask(13, "Late task", TODAY.AddDays(-1), true)], [new TodayAnswer(new OwedOnTask(11, "Late review", new OwedOfKind(OwedKind.Review, 1, TODAY)), false)], [], []));
        AnswerMine(Owed(11, OwedKind.Review), Assigned(13, TODAY.AddDays(-1)), Owed(12, OwedKind.Decision));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(["next-decision-12"], RowIds(home));
    }

    [Fact]
    public async Task A_review_and_decisions_on_one_task_are_a_line_each_and_follow_the_answers_live()
    {
        AnswerMine(Owing(11, new OwedOfKind(OwedKind.Review, 1, TODAY.AddDays(1)), new OwedOfKind(OwedKind.Decision, 2, TODAY.AddDays(2))), Assigned(13, TODAY.AddDays(1)));
        IRenderedComponent<Home> home = RenderSignedIn<Home>(DefaultServerAnswers.ADMIN);

        Assert.Equal(["next-review-11", "next-task-13", "next-decision-11"], RowIds(home));
        Assert.Contains("Review you owe", home.Find("#next-review-11").TextContent);
        Assert.Contains("2 decisions you owe", home.Find("#next-decision-11").TextContent);
        Assert.Equal("Thursday", home.Find("#next-decision-11 .due-when").TextContent);

        AnswerMine(Owing(11, new OwedOfKind(OwedKind.Decision, 1, TODAY.AddDays(2))));
        await home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id)));

        Assert.Equal(["next-decision-11"], RowIds(home));
        Assert.Contains("Decision you owe", home.Find("#next-decision-11").TextContent);
    }

    [Fact]
    public void A_kind_the_Today_strip_shows_leaves_the_other_kind_of_the_task_in_the_list()
    {
        OwedOfKind review = new(OwedKind.Review, 1, TODAY);
        AnswerToday(11, review);
        AnswerMine(Owing(11, review, new OwedOfKind(OwedKind.Decision, 1, TODAY.AddDays(3))));

        Assert.Equal(["next-decision-11"], RowIds(Render<Home>()));
    }

    [Theory]
    [InlineData("en", 1, "Review you owe", "Decision you owe")]
    [InlineData("en", 2, "2 reviews you owe", "2 decisions you owe")]
    [InlineData("ar", 1, "مراجعة مطلوبة منك", "قرار مطلوب منك")]
    [InlineData("ar", 2, "مراجعتان مطلوبتان منك", "قراران مطلوبان منك")]
    [InlineData("ar", 5, "5 مراجعات مطلوبة منك", "5 قرارات مطلوبة منك")]
    [InlineData("ar", 11, "11 مراجعةً مطلوبة منك", "11 قرارًا مطلوبًا منك")]
    [InlineData("ar", 100, "100 مراجعة مطلوبة منك", "100 قرار مطلوب منك")]
    public void What_is_owed_is_counted_in_the_words_of_the_language(string code, int count, string reviews, string decisions)
    {
        UseLanguage(code);
        AnswerMine(Owing(11, new OwedOfKind(OwedKind.Review, count, TODAY.AddDays(1)), new OwedOfKind(OwedKind.Decision, count, TODAY.AddDays(1))));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(reviews, home.Find("#next-review-11 .home-cue").TextContent);
        Assert.Equal(decisions, home.Find("#next-decision-11 .home-cue").TextContent);
    }

    [Theory]
    [InlineData("en", 1, "Questions to answer")]
    [InlineData("en", 2, "2 sets of questions to answer")]
    [InlineData("ar", 1, "أسئلة تنتظر إجابتك")]
    [InlineData("ar", 2, "مجموعتا أسئلة تنتظران إجابتك")]
    [InlineData("ar", 5, "5 مجموعات أسئلة تنتظر إجابتك")]
    [InlineData("ar", 11, "11 مجموعة أسئلة تنتظر إجابتك")]
    public void Questions_to_answer_are_marked_on_the_task_without_a_date(string code, int count, string words)
    {
        UseLanguage(code);

        IRenderedComponent<OwedMarks> marks = Render<OwedMarks>(parameters => parameters.Add(shown => shown.Row, Owing(11, new OwedOfKind(OwedKind.WizardRound, count, null))));

        Assert.Equal(words, marks.Find(".owed-mark").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", 1, "Stalled: ask somebody else")]
    [InlineData("en", 2, "2 stalled: ask somebody else")]
    [InlineData("ar", 1, "طلب متوقف: اطلب من شخص آخر")]
    [InlineData("ar", 2, "طلبان متوقفان: اطلب من شخص آخر")]
    [InlineData("ar", 5, "5 طلبات متوقفة: اطلب من شخص آخر")]
    public void Somebody_else_to_ask_is_marked_on_the_task_and_listed_up_next(string code, int count, string words)
    {
        UseLanguage(code);
        MyTaskRow stalled = Owing(11, new OwedOfKind(OwedKind.StalledAsk, count, null));
        AnswerMine(stalled);

        Assert.Equal(words, Render<OwedMarks>(parameters => parameters.Add(shown => shown.Row, stalled)).Find(".owed-mark").TextContent.Trim());
        Assert.Contains(words, RenderSignedIn<Home>(DefaultServerAnswers.ADMIN).Find("#next-stalledask-11").TextContent);
    }

    [Fact]
    public async Task Requests_to_triage_are_listed_and_followed_live()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(team => new TeamRights(null, team.Id == DefaultServerAnswers.ART ? TeamRight.Dispatch : TeamRight.None)));

        IRenderedComponent<Home> home = RenderSignedIn<Home>(DefaultServerAnswers.ADMIN);

        Assert.Equal(["next-intake-21"], RowIds(home));
        Assert.Equal(IntakePage.PathOf(1, 21), home.Find("#next-intake-21 a").GetAttribute("href"));

        Server.Answer<IIntakeService, IReadOnlyList<IntakeGroup>>(service => service.GetIntakeAsync(default!, default), [DefaultServerAnswers.INTAKE_GROUPS[1]]);
        await home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Intake, 1)));

        Assert.Empty(RowIds(home));
    }

    [Theory]
    [InlineData("en", "Nothing else is waiting for you.")]
    [InlineData("ar", "لا شيء آخر بانتظارك.")]
    public void With_nothing_waiting_it_says_so(string code, string message)
    {
        UseLanguage(code);

        Assert.StartsWith(message, Render<Home>().Find("#up-next p.text-muted").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_long_list_shows_its_first_five_or_at_full_width_ten_and_the_rest_on_asking()
    {
        AnswerMine(Enumerable.Range(1, 12).Select(day => Assigned(100 + day, TODAY.AddDays(day))).ToArray());
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView([new TodayTask(99, "Late task", TODAY.AddDays(-1), true)], [], [], []));
        Assert.Equal(5, RowIds(Render<Home>()).Count);
        Server.Answer<IHomePageService, WidgetArrangement>(service => service.GetArrangementAsync(default), WidgetArrangement.START.Sized(WidgetKind.UpNext, true));
        IRenderedComponent<Home> home = Render<Home>();
        Assert.Equal(10, RowIds(home).Count);
        Assert.Equal("Show all 12", home.Find("#up-next-all").TextContent.Trim());

        home.Find("#up-next-all").Click();

        Assert.Equal(12, RowIds(home).Count);
        Assert.Empty(home.FindAll("#up-next-all"));
        Assert.Equal("next-task-111-open", _elements.Focused[^1]);
    }

    [Fact]
    public async Task Closing_a_task_returns_focus_to_its_line()
    {
        AnswerMine(Owed(11, OwedKind.Review), Owed(12, OwedKind.Decision));
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo(Home.PathOf(12));
        IRenderedComponent<Home> home = Render<Home>();

        await home.InvokeAsync(() => navigation.NavigateTo(Home.ROUTE));

        home.WaitForAssertion(() => Assert.Equal("next-decision-12-open", _elements.Focused[^1]));
    }

    [Theory]
    [InlineData("today-review-11")]
    [InlineData("next-decision-11")]
    public async Task Closing_a_task_returns_focus_once_to_the_line_it_was_opened_from(string lineId)
    {
        OwedOfKind review = new(OwedKind.Review, 1, TODAY);
        AnswerToday(11, review);
        AnswerMine(Owing(11, review, new OwedOfKind(OwedKind.Decision, 1, TODAY.AddDays(3))));
        IRenderedComponent<Home> home = Render<Home>();

        await OpenAsync(home, lineId);
        await CloseAsync(home);

        Assert.Equal([$"{lineId}-open"], FocusedLines);
    }

    [Fact]
    public async Task Closing_a_task_opened_from_its_second_line_returns_focus_to_that_line()
    {
        AnswerMine(Owing(11, new OwedOfKind(OwedKind.Review, 1, TODAY.AddDays(1)), new OwedOfKind(OwedKind.Decision, 1, TODAY.AddDays(3))));
        IRenderedComponent<Home> home = Render<Home>();

        await OpenAsync(home, "next-decision-11");
        await CloseAsync(home);

        Assert.Equal(["next-decision-11-open"], FocusedLines);
    }

    [Fact]
    public async Task Closing_a_task_whose_line_was_answered_returns_focus_to_its_other_line_or_the_one_now_in_its_place()
    {
        OwedOfKind decision = new(OwedKind.Decision, 1, TODAY.AddDays(3));
        AnswerMine(Owed(10, OwedKind.Review), Owing(11, new OwedOfKind(OwedKind.Review, 1, TODAY.AddDays(1)), decision), Owed(14, OwedKind.Review));
        IRenderedComponent<Home> home = RenderSignedIn<Home>(DefaultServerAnswers.ADMIN);

        await OpenAsync(home, "next-review-11");
        await AnswerMineLiveAsync(home, Owed(10, OwedKind.Review), Owing(11, decision), Owed(14, OwedKind.Review));
        await CloseAsync(home);
        await OpenAsync(home, "next-decision-11");
        await AnswerMineLiveAsync(home, Owed(10, OwedKind.Review), Owed(14, OwedKind.Review));
        await CloseAsync(home);

        Assert.Equal(["next-decision-11-open", "next-review-14-open"], FocusedLines);
    }

    private async Task OpenAsync(IRenderedComponent<Home> home, string lineId)
    {
        IElement link = home.Find($"#{lineId}-open");
        string href = link.GetAttribute("href")!;
        await link.ClickAsync(new MouseEventArgs());
        await home.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(href));
    }

    private async Task CloseAsync(IRenderedComponent<Home> home)
    {
        int before = FocusedLines.Count;
        await home.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(Home.ROUTE));
        home.WaitForAssertion(() => Assert.True(FocusedLines.Count > before));
    }

    private Task AnswerMineLiveAsync(IRenderedComponent<Home> home, params MyTaskRow[] rows)
    {
        AnswerMine(rows);
        return home.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id)));
    }

    private static List<string?> RowIds(IRenderedComponent<Home> home) => home.FindAll("#up-next-list > li").Select(item => item.Id).ToList();

    private static MyTaskRow Owed(int id, OwedKind kind) => Owing(id, new OwedOfKind(kind, 1, TODAY.AddDays(id - 10)));

    private static MyTaskRow Owing(long id, params OwedOfKind[] owed) => new(new TaskRow(id, $"Task {id}", WorkStatus.InProgress, 0), 1, false) { Owed = owed };

    private static MyTaskRow Assigned(long id, DateOnly? due) => new(new TaskRow(id, $"Task {id}", WorkStatus.ToDo, 0, DueDate: due), 1, true);

    private void AnswerToday(long id, params OwedOfKind[] owed) => Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default),
        new TodayView([], owed.Select(ofKind => new TodayAnswer(new OwedOnTask(id, $"Task {id}", ofKind), false)).ToList(), [], []));

    private void AnswerMine(params MyTaskRow[] rows) =>
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MyTaskLists.Of(rows));
}
