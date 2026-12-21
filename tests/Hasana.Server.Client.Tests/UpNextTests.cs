using Bunit;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class UpNextTests : LocalisedContextBase
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();

    public UpNextTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("en", "Up next", "Review you owe", "Due tomorrow", "Due in 2 days", "Your task")]
    [InlineData("ar", "التالي", "مراجعة مطلوبة منك", "الموعد: غدًا", "الموعد: بعد يومين", "مهمتك")]
    public void What_waits_after_today_is_listed_the_soonest_first(string code, string title, string review, string tomorrow, string later, string own)
    {
        UseLanguage(code);
        AnswerMine(Assigned(14, null), Assigned(13, TODAY.AddDays(20)), Owed(12, OwedKind.Decision), Owed(11, OwedKind.Review));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(title, home.Find("#up-next h2").TextContent.Trim());
        Assert.Equal(["next-review-11", "next-decision-12", "next-task-13", "next-task-14"], RowIds(home));
        Assert.Contains(review, home.Find("#next-review-11").TextContent);
        Assert.Equal(tomorrow, home.Find("#next-review-11 .due-when").TextContent);
        Assert.Equal(later, home.Find("#next-decision-12 .due-when").TextContent);
        Assert.Contains(own, home.Find("#next-task-14").TextContent);
        Assert.Empty(home.FindAll("#next-task-14 .due-when"));
        Assert.Equal(Home.PathOf(11), home.Find("#next-review-11 a").GetAttribute("href"));
        AssertFitsAPhone(home);
    }

    [Fact]
    public void What_the_Today_strip_shows_is_not_listed_again()
    {
        Server.Answer<IMyWorkService, TodayView>(service => service.GetTodayAsync(default), new TodayView(
            [new TodayTask(13, "Late task", TODAY.AddDays(-1), true)], [new TodayAnswer(11, "Late review", OwedKind.Review, TODAY, false)], [], []));
        AnswerMine(Owed(11, OwedKind.Review), Assigned(13, TODAY.AddDays(-1)), Owed(12, OwedKind.Decision));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(["next-decision-12"], RowIds(home));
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
    public void A_long_list_shows_its_first_ten_and_the_rest_on_asking()
    {
        AnswerMine(Enumerable.Range(1, 12).Select(day => Assigned(100 + day, TODAY.AddDays(day))).ToArray());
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

    private static List<string?> RowIds(IRenderedComponent<Home> home) => home.FindAll("#up-next-list > li").Select(item => item.Id).ToList();

    private static MyTaskRow Owed(int id, OwedKind kind) =>
        new(new TaskRow(id, $"Task {id}", WorkStatus.InProgress, 0), 1, false, Owed: kind, AnswerDue: TODAY.AddDays(id - 10));

    private static MyTaskRow Assigned(long id, DateOnly? due) => new(new TaskRow(id, $"Task {id}", WorkStatus.ToDo, 0, DueDate: due), 1, true);

    private void AnswerMine(params MyTaskRow[] rows) =>
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks(rows, [], []));
}
