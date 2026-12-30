using AngleSharp.Dom;
using Bunit;
using Hasana.Application.DailyRoutines;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.DailyRoutines;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class DailyRoutineRingTests : LocalisedContextBase
{
    public static readonly TheoryData<DailyRoutineView> NOT_SHOWN = [DailyRoutineView.NONE, DailyRoutineView.Beginning(TimeSpan.FromHours(1)), DailyRoutineView.Finished(isJustNow: false)];

    private static readonly DailyRoutineView ONE_OF_THREE = Open((DailyRoutineStep.Inbox, 3), (DailyRoutineStep.LateTasks, 2), (DailyRoutineStep.PlannedWork, 0));

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserDocument _document = new();

    public DailyRoutineRingTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserDocument>(_document);
        Answer(ONE_OF_THREE);
    }

    [Theory]
    [InlineData("en", "Daily routine: 1 of 3 steps done", "Daily routine", "About 2 minutes left", "Look at the Inbox", "3 new", "2 late", "Done", "Skip today", "Next")]
    [InlineData("ar", "الروتين اليومي: أُنجز 1 من 3 من الخطوات", "الروتين اليومي", "بقيت نحو دقيقتين", "راجع الوارد", "3 عناصر جديدة", "مهمتان متأخرتان", "تم", "تخطَّ اليوم", "التالي")]
    public void The_ring_and_its_panel_tell_what_is_left_in_the_interface_language(string code, string label, string title, string minutes, string inbox, string fresh, string late, string done, string skip, string next)
    {
        UseLanguage(code);

        IRenderedComponent<DailyRoutineRing> ring = RenderRing();

        Assert.Equal("1/3", ring.Find("#daily-routine").TextContent.Trim());
        Assert.Equal(label, ring.Find("#daily-routine").GetAttribute("aria-label"));
        Assert.Empty(ring.FindAll("#daily-routine-panel"));
        ring.Find("#daily-routine").Click();
        Assert.Equal(title, ring.Find("h2").TextContent);
        Assert.Equal(minutes, ring.Find("#daily-routine-minutes").TextContent);
        Assert.Equal(inbox, ring.Find(".daily-routine-name").TextContent);
        Assert.Equal([fresh, late, done], ring.FindAll(".daily-routine-left").Select(left => left.TextContent));
        Assert.Equal(skip, ring.Find("#daily-routine-skip").TextContent.Trim());
        Assert.Equal(next, ring.Find("#daily-routine-next").TextContent);
        AssertFitsAPhone(ring);
    }

    [Fact]
    public void A_step_is_a_link_to_the_page_where_its_work_is_and_has_no_tick()
    {
        Answer(Open((DailyRoutineStep.Inbox, 1), (DailyRoutineStep.LateTasks, 1), (DailyRoutineStep.Answers, 1), (DailyRoutineStep.PlannedWork, 1)));

        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();

        Assert.Equal([InboxPage.ROUTE, MyTasksPage.ROUTE, MyTasksPage.ROUTE, MyTasksPage.ROUTE], ring.FindAll("ol a").Select(step => step.GetAttribute("href")));
        Assert.Empty(ring.FindAll("input"));
        Assert.Equal(["1 waiting", "Nothing planned"], ring.FindAll(".daily-routine-left").Skip(2).Select(left => left.TextContent));
    }

    [Fact]
    public void The_button_starts_the_first_step_left_and_goes_on_to_it_once_one_is_done()
    {
        Answer(Open((DailyRoutineStep.Inbox, 1), (DailyRoutineStep.LateTasks, 1)));
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        Assert.Equal(("Start", InboxPage.ROUTE), NextOf(ring));

        Answer(Open((DailyRoutineStep.Inbox, 0), (DailyRoutineStep.LateTasks, 1)));
        Raise(ring, new LiveItem(LiveItemKind.Inbox, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal(("Next", MyTasksPage.ROUTE), NextOf(ring));
        Assert.Equal("Deal with late tasks", ring.Find("a[aria-current=step] .daily-routine-name").TextContent);
    }

    [Theory]
    [InlineData(LiveItemKind.Inbox)]
    [InlineData(LiveItemKind.MyWork)]
    [InlineData(LiveItemKind.DailyRoutine)]
    public void The_ring_and_the_open_panel_follow_the_work(LiveItemKind kind)
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();

        Answer(Open((DailyRoutineStep.Inbox, 0), (DailyRoutineStep.LateTasks, 1), (DailyRoutineStep.PlannedWork, 0)));
        Raise(ring, new LiveItem(kind, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal("2/3", ring.Find("#daily-routine").TextContent.Trim());
        Assert.Equal(["Done", "1 late", "Done"], ring.FindAll(".daily-routine-left").Select(left => left.TextContent));
    }

    [Fact]
    public void Changed_settings_are_followed()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();

        Answer(DailyRoutineView.NONE);
        Raise(ring, LiveItem.DailyRoutineSettings);
        ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(6)));

        ring.WaitForAssertion(() => Assert.Empty(ring.FindAll("#daily-routine")));
    }

    [Theory]
    [InlineData("en", "All done for today")]
    [InlineData("ar", "اكتملت خطوات اليوم")]
    public void Once_every_step_is_done_the_ring_says_so_and_disappears(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Assert.Empty(ring.Find("[role=status]").TextContent);

        Answer(DailyRoutineView.Finished(isJustNow: false));
        Raise(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal(words, ring.Find("#daily-routine").TextContent.Trim());
        Assert.Equal(words, ring.Find("[role=status]").TextContent);
        ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(8)));
        ring.WaitForAssertion(() => Assert.Empty(ring.FindAll("#daily-routine")));
        Assert.Empty(ring.Find("[role=status]").TextContent);
    }

    [Fact]
    public void An_open_panel_says_that_all_is_done_until_it_is_closed()
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        Answer(DailyRoutineView.Finished(isJustNow: true));
        Raise(ring, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));

        ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(30)));
        Assert.Contains("All done for today", ring.Find("#daily-routine-panel").TextContent, StringComparison.Ordinal);
        ring.Find("#daily-routine").Click();

        Assert.Empty(ring.FindAll("#daily-routine"));
    }

    [Theory]
    [MemberData(nameof(NOT_SHOWN))]
    public void Without_a_routine_open_now_nothing_shows(DailyRoutineView routine)
    {
        Answer(routine);

        IRenderedComponent<DailyRoutineRing> ring = RenderRing();

        Assert.Empty(ring.FindAll("button"));
        Assert.Empty(ring.Find("[role=status]").TextContent);
    }

    [Fact]
    public void The_ring_appears_by_itself_soon_after_the_Reminder_hour()
    {
        Answer(DailyRoutineView.Beginning(TimeSpan.FromMinutes(30)));
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Answer(ONE_OF_THREE);

        ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1)));
        Assert.Empty(ring.FindAll("#daily-routine"));
        ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(21)));

        ring.WaitForAssertion(() => Assert.Equal("1/3", ring.Find("#daily-routine").TextContent.Trim()));
        Assert.Empty(ring.FindAll("#daily-routine-panel"));
    }

    [Fact]
    public async Task A_hidden_page_leaves_it_to_the_one_looked_at_and_reads_once_it_shows_again()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        await ring.InvokeAsync(_document.HideAsync);
        Answer(DailyRoutineView.Finished(isJustNow: false));

        await ring.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id)));
        Assert.Single(Server.CallsTo<IDailyRoutineService>(service => service.GetAsync(default)));
        await ring.InvokeAsync(_document.ShowAsync);

        Assert.Equal("All done for today", ring.Find("[role=status]").TextContent);
    }

    [Fact]
    public async Task Skip_today_hides_the_ring()
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        Answer(DailyRoutineView.NONE);

        await ring.Find("#daily-routine-skip").ClickAsync(new MouseEventArgs());

        Assert.Single(Server.CallsTo<IDailyRoutineService>(service => service.SkipTodayAsync(default)));
        Assert.Empty(ring.FindAll("#daily-routine, #daily-routine-panel"));
        Assert.Empty(ring.Find("[role=status]").TextContent);
    }

    [Fact]
    public async Task A_skip_that_is_refused_says_why_in_the_panel()
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        Server.Refuse<IDailyRoutineService>(service => service.SkipTodayAsync(default), Refusal.NoConnection);

        await ring.Find("#daily-routine-skip").ClickAsync(new MouseEventArgs());

        Assert.NotEmpty(ring.Find("#daily-routine-panel [role=alert]").TextContent);
    }

    [Fact]
    public async Task Escape_and_opening_a_page_close_the_panel()
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        await ring.Find(".dropdown").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(ring.FindAll("#daily-routine-panel"));

        ring.Find("#daily-routine").Click();
        await ring.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo(InboxPage.ROUTE));

        ring.WaitForAssertion(() => Assert.Empty(ring.FindAll("#daily-routine-panel")));
        Assert.Equal("1/3", ring.Find("#daily-routine").TextContent.Trim());
    }

    [Fact]
    public void Every_page_has_the_ring_in_its_top_bar_beside_search_create_and_account()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(["daily-routine", "create-menu", "account-menu"], shell.FindAll("nav.app-topbar .dropdown > button").Select(button => button.Id));
        Assert.Empty(shell.FindAll("#daily-routine-panel"));
    }

    private static DailyRoutineView Open(params (DailyRoutineStep Step, int LeftCount)[] steps) =>
        DailyRoutineView.Open(steps.Select(step => DailyRoutineStepView.Of(step.Step, step.LeftCount)).ToList());

    private static (string Text, string? Href) NextOf(IRenderedComponent<DailyRoutineRing> ring)
    {
        IElement next = ring.Find("#daily-routine-next");
        return (next.TextContent, next.GetAttribute("href"));
    }

    private void Answer(DailyRoutineView routine) => Server.Answer<IDailyRoutineService, DailyRoutineView>(service => service.GetAsync(default), routine);

    private void Raise(IRenderedComponent<DailyRoutineRing> ring, LiveItem item) => ring.InvokeAsync(() => _feed.RaiseAsync(item));

    private IRenderedComponent<DailyRoutineRing> RenderRing() => RenderSignedIn<DailyRoutineRing>(DefaultServerAnswers.ADMIN);

    private IRenderedComponent<DailyRoutineRing> OpenPanel()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        ring.Find("#daily-routine").Click();
        return ring;
    }
}
