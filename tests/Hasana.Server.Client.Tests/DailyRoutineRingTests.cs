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
    private static readonly DateOnly TODAY = new(2026, 12, 8);

    public static readonly TheoryData<DailyRoutineView> NOT_SHOWN = [DailyRoutineView.NONE, DailyRoutineView.Beginning(TimeSpan.FromHours(1)), DailyRoutineView.Finished(TODAY, isSaid: true)];

    private static readonly DailyRoutineView ONE_OF_THREE = Open((DailyRoutineStep.Inbox, 3), (DailyRoutineStep.LateTasks, 2), (DailyRoutineStep.PlannedWork, 0));

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserDocument _document = new();
    private readonly StubBrowserElements _elements = new();

    private IReadOnlyList<RecordedCall> Reads => Server.CallsTo<IDailyRoutineService>(service => service.GetAsync(default));

    private IReadOnlyList<RecordedCall> NotedSaid => Server.CallsTo<IDailyRoutineService>(service => service.NoteDoneSaidAsync(default));

    public DailyRoutineRingTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserDocument>(_document);
        Services.AddSingleton<IBrowserElements>(_elements);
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
        Answer(Open((DailyRoutineStep.Inbox, 1), (DailyRoutineStep.LateTasks, 1), (DailyRoutineStep.Answers, 1), (DailyRoutineStep.PlannedWork, 1), (DailyRoutineStep.TodaysUpdate, 1)));

        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();

        Assert.Equal([InboxPage.ROUTE, MyTasksPage.ROUTE, MyTasksPage.ROUTE, MyTasksPage.ROUTE, "/#todays-update"], ring.FindAll("ol a").Select(step => step.GetAttribute("href")));
        Assert.Empty(ring.FindAll("input"));
        Assert.Equal(["1 waiting", "Nothing planned", "Not written"], ring.FindAll(".daily-routine-left").Skip(2).Select(left => left.TextContent));
    }

    [Fact]
    public async Task The_button_starts_the_first_step_left_and_goes_on_to_it_once_one_is_done()
    {
        Answer(Open((DailyRoutineStep.Inbox, 1), (DailyRoutineStep.LateTasks, 1)));
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        Assert.Equal(("Start", InboxPage.ROUTE), NextOf(ring));

        Answer(Open((DailyRoutineStep.Inbox, 0), (DailyRoutineStep.LateTasks, 1)));
        await RaiseAsync(ring, new LiveItem(LiveItemKind.Inbox, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal(("Next", MyTasksPage.ROUTE), NextOf(ring));
        Assert.Equal("Deal with late tasks", ring.Find("a[aria-current=step] .daily-routine-name").TextContent);
    }

    [Theory]
    [InlineData(LiveItemKind.Inbox)]
    [InlineData(LiveItemKind.MyWork)]
    [InlineData(LiveItemKind.DailyRoutine)]
    public async Task The_ring_and_the_open_panel_follow_the_work(LiveItemKind kind)
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();

        Answer(Open((DailyRoutineStep.Inbox, 0), (DailyRoutineStep.LateTasks, 1), (DailyRoutineStep.PlannedWork, 0)));
        await RaiseAsync(ring, new LiveItem(kind, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal("2/3", ring.Find("#daily-routine").TextContent.Trim());
        Assert.Equal(["Done", "1 late", "Done"], ring.FindAll(".daily-routine-left").Select(left => left.TextContent));
    }

    [Theory]
    [InlineData("en", "30 min", "Daily routine: 1 of 3 steps done, 30 minutes until the deadline", "Finish by 13:00", "Finish by 13:00, in 30 minutes", "1 min", "Finish by 13:00, in 1 minute", "The deadline was 13:00. Finishing late is fine.")]
    [InlineData("ar", "30 د", "الروتين اليومي: أُنجز 1 من 3 من الخطوات، والموعد بعد 30 دقيقة", "أنهه قبل 13:00", "أنهه قبل 13:00، خلال 30 دقيقة", "1 د", "أنهه قبل 13:00، خلال دقيقة واحدة", "كان الموعد 13:00. لا بأس بإنهائه متأخرًا.")]
    public async Task From_the_reminder_to_the_deadline_it_warns_with_the_minutes_left_and_is_plain_before_and_after(string code, string half, string label, string by, string soon, string last, string lastWords, string passed)
    {
        UseLanguage(code);
        Answer(OneOfThreeIn(45));
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        AssertShows(ring, (false, "1/3", by));

        await PassAsync(ring, TimeSpan.FromMinutes(15));

        Assert.Equal(label, ring.Find("#daily-routine").GetAttribute("aria-label"));
        AssertShows(ring, (true, half, soon));
        await PassAsync(ring, TimeSpan.FromMinutes(29));
        AssertShows(ring, (true, last, lastWords));
        await PassAsync(ring, TimeSpan.FromMinutes(1));
        AssertShows(ring, (false, "1/3", passed));
        Assert.NotNull(NextOf(ring).Href);
    }

    [Theory]
    [InlineData(30, "30 min")]
    [InlineData(29.01, "30 min")]
    [InlineData(0.1, "1 min")]
    public void Opened_while_the_deadline_is_near_it_warns_at_once(double minutes, string words)
    {
        Answer(OneOfThreeIn(minutes));

        IRenderedComponent<DailyRoutineRing> ring = RenderRing();

        Assert.Equal(words, ring.Find("#daily-routine.is-warning").TextContent.Trim());
    }

    [Fact]
    public async Task Without_a_reminder_it_never_warns_and_still_names_the_deadline()
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();

        await PassAsync(ring, TimeSpan.FromMinutes(59));
        AssertShows(ring, (false, "1/3", "Finish by 13:00"));
        await PassAsync(ring, TimeSpan.FromMinutes(1));

        AssertShows(ring, (false, "1/3", "The deadline was 13:00. Finishing late is fine."));
    }

    [Fact]
    public async Task Once_nothing_is_left_it_warns_no_more()
    {
        Answer(OneOfThreeIn(20));
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Assert.NotEmpty(ring.FindAll(".is-warning"));

        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));
        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        Assert.Empty(ring.FindAll(".is-warning"));
        Assert.Equal("All done for today", ring.Find("#daily-routine").TextContent.Trim());
    }

    [Fact]
    public async Task Changed_settings_are_followed()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();

        Answer(DailyRoutineView.NONE);
        Task raised = RaiseAsync(ring, LiveItem.DailyRoutineSettings);
        await ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(6)));
        await raised;

        ring.WaitForAssertion(() => Assert.Empty(ring.FindAll("#daily-routine")));
    }

    [Theory]
    [InlineData("en", "All done for today")]
    [InlineData("ar", "اكتملت خطوات اليوم")]
    public async Task Once_every_step_is_done_the_ring_says_so_and_disappears(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Assert.Empty(ring.Find("[role=status]").TextContent);

        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));
        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        Assert.Single(NotedSaid);
        Answer(DailyRoutineView.Finished(TODAY, isSaid: true));
        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));
        Assert.Equal(words, ring.Find("#daily-routine").TextContent.Trim());
        Assert.Equal(words, ring.Find("[role=status]").TextContent);
        await ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(8)));
        ring.WaitForAssertion(() => Assert.Empty(ring.FindAll("#daily-routine")));
        Assert.Empty(ring.Find("[role=status]").TextContent);
    }

    [Fact]
    public async Task An_open_panel_says_that_all_is_done_until_it_is_closed()
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));
        await RaiseAsync(ring, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));

        await ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(30)));
        Assert.Contains("All done for today", ring.Find("#daily-routine-panel").TextContent, StringComparison.Ordinal);
        ring.Find("#daily-routine").Click();

        Assert.Empty(ring.FindAll("#daily-routine"));
        Assert.Equal(["create-menu"], _elements.FocusedIfLost);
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
    public async Task The_ring_appears_by_itself_soon_after_the_Reminder_hour()
    {
        Answer(DailyRoutineView.Beginning(TimeSpan.FromMinutes(30)));
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Answer(ONE_OF_THREE);

        await ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromMinutes(30) - TimeSpan.FromSeconds(1)));
        Assert.Empty(ring.FindAll("#daily-routine"));
        await ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(21)));

        ring.WaitForAssertion(() => Assert.Equal("1/3", ring.Find("#daily-routine").TextContent.Trim()));
        Assert.Empty(ring.FindAll("#daily-routine-panel"));
    }

    [Fact]
    public async Task A_hidden_page_leaves_it_to_the_one_looked_at_and_reads_once_it_shows_again()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        await ring.InvokeAsync(_document.HideAsync);
        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));

        await RaiseAsync(ring, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));
        Assert.Single(Reads);
        Assert.Empty(NotedSaid);
        await ring.InvokeAsync(_document.ShowAsync);

        Assert.Equal("All done for today", ring.Find("[role=status]").TextContent);
    }

    [Fact]
    public async Task A_page_left_hidden_since_it_said_so_says_it_of_the_next_day_too()
    {
        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        await ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(8)));
        ring.WaitForAssertion(() => Assert.Empty(ring.FindAll("#daily-routine")));
        await ring.InvokeAsync(_document.HideAsync);

        Answer(DailyRoutineView.Finished(TODAY.AddDays(1), isSaid: false));
        await ring.InvokeAsync(_document.ShowAsync);

        Assert.Equal("All done for today", ring.Find("[role=status]").TextContent);
        Assert.Equal(2, NotedSaid.Count);
    }

    [Fact]
    public async Task A_page_opened_hidden_reads_nothing_until_it_shows()
    {
        _document.IsHidden = true;
        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));

        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Assert.Empty(Reads);
        await ring.InvokeAsync(_document.ShowAsync);

        Assert.Equal("All done for today", ring.Find("[role=status]").TextContent);
        Assert.Single(NotedSaid);
    }

    [Fact]
    public async Task A_page_hidden_before_the_answer_comes_leaves_the_message_to_the_next_one_that_shows()
    {
        TaskCompletionSource<DailyRoutineView> held = Server.Hold<IDailyRoutineService, DailyRoutineView>(service => service.GetAsync(default));
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        await ring.InvokeAsync(_document.HideAsync);

        held.SetResult(DailyRoutineView.Finished(TODAY, isSaid: false));
        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));
        await ring.InvokeAsync(() => Task.CompletedTask);
        Assert.Empty(ring.FindAll("#daily-routine"));
        Assert.Empty(NotedSaid);
        await ring.InvokeAsync(_document.ShowAsync);

        ring.WaitForAssertion(() => Assert.Equal("All done for today", ring.Find("[role=status]").TextContent));
        Assert.Single(NotedSaid);
    }

    [Fact]
    public async Task A_day_finished_and_said_elsewhere_ends_without_a_word()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();

        Answer(DailyRoutineView.Finished(TODAY, isSaid: true));
        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        Assert.Empty(ring.FindAll("#daily-routine"));
        Assert.Empty(ring.Find("[role=status]").TextContent);
        Assert.Empty(NotedSaid);
    }

    [Fact]
    public async Task When_noting_that_it_was_said_fails_the_same_page_says_it_no_second_time_and_notes_it_later()
    {
        Server.Fault<IDailyRoutineService>(service => service.NoteDoneSaidAsync(default), new HttpRequestException("Down."));
        Answer(DailyRoutineView.Finished(TODAY, isSaid: false));
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        await ring.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(8)));
        ring.WaitForAssertion(() => Assert.Empty(ring.FindAll("#daily-routine")));

        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        Assert.Empty(ring.FindAll("#daily-routine"));
        Assert.Equal(2, NotedSaid.Count);
    }

    [Theory]
    [MemberData(nameof(NOT_SHOWN))]
    public async Task Without_a_routine_open_work_makes_it_read_nothing_but_settings_and_teams_do(DailyRoutineView routine)
    {
        Answer(routine);
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();

        await RaiseAsync(ring, new LiveItem(LiveItemKind.Inbox, DefaultServerAnswers.ADMIN.Id));
        await RaiseAsync(ring, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));
        Assert.Single(Reads);
        Answer(ONE_OF_THREE);
        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal("1/3", ring.Find("#daily-routine").TextContent.Trim());
        Assert.Contains(new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id), _feed.Watching);
        Assert.Contains(LiveItem.DailyRoutineSettings, _feed.Watching);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_read_that_fails_or_times_out_shows_no_ring_or_keeps_the_one_shown(bool isTimeout)
    {
        FailReads(isTimeout);
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Assert.Empty(ring.FindAll("#daily-routine"));
        Answer(ONE_OF_THREE);
        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        FailReads(isTimeout);
        await RaiseAsync(ring, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal("1/3", ring.Find("#daily-routine").TextContent.Trim());
    }

    [Fact]
    public async Task A_read_that_never_answers_leaves_the_rest_of_the_top_bar_working()
    {
        Server.Hold<IDailyRoutineService, DailyRoutineView>(service => service.GetAsync(default));

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.Find("#account-menu").ClickAsync(new MouseEventArgs());

        Assert.Empty(shell.FindAll("#daily-routine"));
        Assert.NotEmpty(shell.FindAll("#account-menu-content"));
    }

    [Fact]
    public async Task Skip_today_leaves_the_focus_on_the_create_menu()
    {
        IRenderedComponent<DailyRoutineRing> ring = OpenPanel();
        Answer(DailyRoutineView.NONE);

        await ring.Find("#daily-routine-skip").ClickAsync(new MouseEventArgs());

        Assert.Equal(["create-menu"], _elements.FocusedIfLost);
    }

    [Fact]
    public async Task A_ring_that_goes_with_its_panel_closed_leaves_the_focus_alone()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        Answer(DailyRoutineView.NONE);

        await RaiseAsync(ring, new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id));

        Assert.Empty(ring.FindAll("#daily-routine"));
        Assert.Empty(_elements.FocusedIfLost);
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
    public void Every_page_has_create_and_the_ring_before_the_search_in_its_top_bar()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(["create-menu", "daily-routine", "search-box", "account-menu"], shell.FindAll("nav.app-topbar .dropdown > button, nav.app-topbar #search-box").Select(button => button.Id));
        Assert.Empty(shell.FindAll("#daily-routine-panel"));
    }

    /// <summary>An open routine whose deadline is an hour away, with no reminder.</summary>
    private static DailyRoutineView Open(params (DailyRoutineStep Step, int LeftCount)[] steps) => OpenUntil(new DailyRoutineDeadline(new TimeOnly(13, 0), TimeSpan.FromHours(1), null), steps);

    private static DailyRoutineView OpenUntil(DailyRoutineDeadline deadline, params (DailyRoutineStep Step, int LeftCount)[] steps) =>
        DailyRoutineView.Open(steps.Select(step => DailyRoutineStepView.Of(step.Step, step.LeftCount)).ToList(), deadline);

    /// <summary>One step of three done of a routine with its deadline at 13:00, in <paramref name="minutes" />, and a reminder half an hour before.</summary>
    private static DailyRoutineView OneOfThreeIn(double minutes) =>
        OpenUntil(new DailyRoutineDeadline(new TimeOnly(13, 0), TimeSpan.FromMinutes(minutes), TimeSpan.FromMinutes(30)), (DailyRoutineStep.Inbox, 3), (DailyRoutineStep.LateTasks, 2), (DailyRoutineStep.PlannedWork, 0));

    private Task PassAsync(IRenderedComponent<DailyRoutineRing> ring, TimeSpan time) => ring.InvokeAsync(() => _clock.Advance(time));

    /// <summary>Fails unless the ring says <c>Ring</c>, with the warning colour or not, and its panel <c>Deadline</c> on the deadline.</summary>
    private static void AssertShows(IRenderedComponent<DailyRoutineRing> ring, (bool IsWarning, string Ring, string Deadline) expected) => ring.WaitForAssertion(() =>
    {
        IElement button = ring.Find("#daily-routine");
        Assert.Equal(expected, (button.ClassList.Contains("is-warning"), button.TextContent.Trim(), Plain(ring.Find("#daily-routine-deadline").TextContent)));
    });

    /// <summary><paramref name="text" /> without the marks that keep a time apart from the words around it.</summary>
    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private static (string Text, string? Href) NextOf(IRenderedComponent<DailyRoutineRing> ring)
    {
        IElement next = ring.Find("#daily-routine-next");
        return (next.TextContent, next.GetAttribute("href"));
    }

    private void Answer(DailyRoutineView routine) => Server.Answer<IDailyRoutineService, DailyRoutineView>(service => service.GetAsync(default), routine);

    private void FailReads(bool isTimeout) => Server.Fault<IDailyRoutineService, DailyRoutineView>(service => service.GetAsync(default), isTimeout ? new TaskCanceledException("Too slow.") : new HttpRequestException("Down."));

    private Task RaiseAsync(IRenderedComponent<DailyRoutineRing> ring, LiveItem item) => ring.InvokeAsync(() => _feed.RaiseAsync(item));

    private IRenderedComponent<DailyRoutineRing> RenderRing() => RenderSignedIn<DailyRoutineRing>(DefaultServerAnswers.ADMIN);

    private IRenderedComponent<DailyRoutineRing> OpenPanel()
    {
        IRenderedComponent<DailyRoutineRing> ring = RenderRing();
        ring.Find("#daily-routine").Click();
        return ring;
    }
}
