using AngleSharp.Dom;
using Bunit;
using Hasana.Application.DailyRoutines;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.DailyRoutines;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class DailyRoutineBarTests : LocalisedContextBase
{
    private const string BAR = "#daily-routine-bar";
    private const string NEXT = "#daily-routine-bar-next";
    private const string STATUS = "#daily-routine-bar-status";

    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static readonly DailyRoutineView INBOX_LEFT = Open((DailyRoutineStep.Inbox, 2), (DailyRoutineStep.LateTasks, 0), (DailyRoutineStep.PlannedWork, 1));
    private static readonly DailyRoutineView INBOX_DONE = Open((DailyRoutineStep.Inbox, 0), (DailyRoutineStep.LateTasks, 0), (DailyRoutineStep.PlannedWork, 1));
    private static readonly DailyRoutineView LATE_LEFT = Open((DailyRoutineStep.Inbox, 0), (DailyRoutineStep.LateTasks, 1), (DailyRoutineStep.PlannedWork, 1));

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserElements _elements = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public DailyRoutineBarTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserElements>(_elements);
        Answer(INBOX_LEFT);
    }

    [Theory]
    [InlineData("en", "Step done: Look at the Inbox", "Next: Plan work for today or later")]
    [InlineData("ar", "اكتملت الخطوة: راجع الوارد", "التالي: خطّط لعمل اليوم أو ما بعده")]
    public async Task Once_the_step_a_page_was_opened_for_is_done_the_bar_names_it_and_the_next_one_left(string code, string done, string next)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        Assert.Empty(shell.FindAll(BAR));
        Assert.Empty(shell.Find(STATUS).TextContent);

        await ChangeAsync(shell, INBOX_DONE);

        Assert.Equal(done, shell.Find($"{BAR} p").TextContent.Trim());
        Assert.Equal(done, shell.Find(STATUS).TextContent);
        Assert.Equal((next, MyTasksPage.ROUTE), (shell.Find(NEXT).TextContent, shell.Find(NEXT).GetAttribute("href")));
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData(DailyRoutineStep.LateTasks)]
    [InlineData(DailyRoutineStep.Answers)]
    [InlineData(DailyRoutineStep.PlannedWork)]
    [InlineData(DailyRoutineStep.TodaysUpdate)]
    public async Task Each_step_after_the_inbox_has_the_bar_once_that_step_is_done(DailyRoutineStep step)
    {
        DailyRoutineStep[] steps = [DailyRoutineStep.Inbox, DailyRoutineStep.LateTasks, DailyRoutineStep.Answers, DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate];
        Answer(Open(steps.Select(item => (item, 1)).ToArray()));
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(step);

        await ChangeAsync(shell, Open(steps.Select(item => (item, item == step || item == DailyRoutineStep.Inbox ? 1 : 0)).ToArray()));
        Assert.Empty(shell.FindAll(BAR));
        await ChangeAsync(shell, Open(steps.Select(item => (item, item == step ? 0 : 1)).ToArray()));

        Assert.Equal(InboxPage.ROUTE, shell.Find(NEXT).GetAttribute("href"));
    }

    [Fact]
    public async Task The_page_keeps_room_for_the_bar_from_when_it_is_opened_until_it_is_left()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Assert.Empty(shell.FindAll(".daily-routine-room"));

        await OpenStepAsync(shell, DailyRoutineStep.Inbox);
        Assert.Single(shell.FindAll(".daily-routine-room"));
        await ChangeAsync(shell, INBOX_DONE);
        Assert.Single(shell.FindAll(".daily-routine-room"));
        Assert.Empty(_elements.FocusedIfLost);
        await GoToAsync(shell, TeamsPage.ROUTE);

        Assert.Empty(shell.FindAll(".daily-routine-room"));
    }

    [Fact]
    public async Task A_page_opened_without_the_routine_has_no_bar()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        await GoToAsync(shell, InboxPage.ROUTE);
        await ChangeAsync(shell, INBOX_DONE);

        Assert.Empty(shell.FindAll($"{BAR}, .daily-routine-room"));
        Assert.Empty(shell.Find(STATUS).TextContent);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task A_step_opened_in_a_tab_or_window_of_its_own_leaves_this_one_without_a_bar(bool isCtrl, bool isMeta, bool isShift)
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.Find("#daily-routine").ClickAsync(new MouseEventArgs());

        await shell.Find("#daily-routine-next").ClickAsync(new MouseEventArgs { CtrlKey = isCtrl, MetaKey = isMeta, ShiftKey = isShift });
        await GoToAsync(shell, InboxPage.ROUTE);
        await ChangeAsync(shell, INBOX_DONE);

        Assert.Empty(shell.FindAll(BAR));
    }

    [Fact]
    public async Task The_bar_stays_while_the_same_page_opens_a_pane_and_goes_for_good_with_the_page()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, INBOX_DONE);

        await GoToAsync(shell, InboxLink.PathOf(InboxView.All, 5));
        Assert.Single(shell.FindAll(BAR));
        await GoToAsync(shell, MyTasksPage.ROUTE);
        Assert.Empty(shell.FindAll(BAR));
        await GoToAsync(shell, InboxPage.ROUTE);

        Assert.Empty(shell.FindAll(BAR));
    }

    [Fact]
    public async Task A_step_that_is_done_already_shows_the_bar_as_its_page_opens()
    {
        Answer(INBOX_DONE);

        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);

        Assert.Equal("Step done: Look at the Inbox", shell.Find(STATUS).TextContent);
    }

    [Fact]
    public async Task A_step_done_between_the_click_and_the_page_shows_the_bar_as_its_page_opens()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.Find("#daily-routine").ClickAsync(new MouseEventArgs());
        await shell.Find("#daily-routine-next").ClickAsync(new MouseEventArgs());

        await ChangeAsync(shell, INBOX_DONE);
        Assert.Empty(shell.FindAll(BAR));
        await GoToAsync(shell, InboxPage.ROUTE);

        Assert.Single(shell.FindAll(BAR));
    }

    [Fact]
    public async Task The_button_goes_on_to_a_step_of_the_same_page_and_the_bar_waits_until_that_one_is_done()
    {
        Answer(LATE_LEFT);
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.LateTasks);
        await ChangeAsync(shell, INBOX_DONE);
        await shell.Find(BAR).FocusInAsync(new FocusEventArgs());

        await shell.Find(NEXT).ClickAsync(new MouseEventArgs());
        await GoToAsync(shell, MyTasksPage.ROUTE);

        Assert.Empty(shell.FindAll(BAR));
        Assert.Empty(shell.Find(STATUS).TextContent);
        Assert.Single(shell.FindAll(".daily-routine-room"));
        Assert.Equal(["create-menu"], _elements.FocusedIfLost);
        await ChangeAsync(shell, Open((DailyRoutineStep.Inbox, 1), (DailyRoutineStep.LateTasks, 0), (DailyRoutineStep.PlannedWork, 0)));
        Assert.Equal("Step done: Plan work for today or later", shell.Find(STATUS).TextContent);
    }

    [Theory]
    [InlineData("en", "Daily routine: all done")]
    [InlineData("ar", "الروتين اليومي: اكتمل")]
    public async Task With_no_step_left_the_bar_alone_says_so_until_it_is_closed(string code, string words)
    {
        UseLanguage(code);
        Answer(INBOX_DONE);
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.PlannedWork);

        await ChangeAsync(shell, DailyRoutineView.Finished(TODAY, isSaid: false));
        await ChangeAsync(shell, DailyRoutineView.Finished(TODAY, isSaid: true));

        Assert.Equal(words, shell.Find($"{BAR} p").TextContent.Trim());
        Assert.Equal(words, shell.Find(STATUS).TextContent);
        Assert.Empty(shell.FindAll($"#daily-routine, {NEXT}"));
        Assert.Equal([words], shell.FindAll("[role=status]").Select(status => status.TextContent.Trim()).Where(said => said.Length > 0));
        Assert.Single(Server.CallsTo<IDailyRoutineService>(service => service.NoteDoneSaidAsync(default)));
        await shell.Find(BAR).FocusInAsync(new FocusEventArgs());
        await shell.Find("#daily-routine-bar-close").ClickAsync(new MouseEventArgs());
        Assert.Empty(shell.FindAll($"{BAR}, .daily-routine-room, #daily-routine"));
        Assert.Equal(["create-menu"], _elements.FocusedIfLost);
    }

    [Fact]
    public async Task What_the_bar_said_is_not_said_beside_the_ring_after_the_page_is_left()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, DailyRoutineView.Finished(TODAY, isSaid: false));

        await GoToAsync(shell, TeamsPage.ROUTE);
        await ChangeAsync(shell, DailyRoutineView.Finished(TODAY, isSaid: false));

        Assert.Empty(shell.FindAll($"{BAR}, #daily-routine"));
    }

    [Fact]
    public async Task On_a_page_without_the_bar_the_ring_says_that_all_is_done()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await GoToAsync(shell, TeamsPage.ROUTE);

        await ChangeAsync(shell, DailyRoutineView.Finished(TODAY, isSaid: false));

        Assert.Equal("All done for today", shell.Find("#daily-routine").TextContent.Trim());
        Assert.Empty(shell.FindAll(BAR));
    }

    [Fact]
    public async Task The_bar_goes_when_its_step_becomes_undone_and_comes_back_once_it_is_done_again()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, INBOX_DONE);

        await ChangeAsync(shell, INBOX_LEFT);
        Assert.Empty(shell.FindAll(BAR));
        Assert.Empty(shell.Find(STATUS).TextContent);
        await ChangeAsync(shell, INBOX_DONE);

        Assert.Single(shell.FindAll(BAR));
        Assert.Empty(_elements.FocusedIfLost);
    }

    [Fact]
    public async Task The_focus_stays_in_the_bar_when_the_last_step_is_done_meanwhile()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, INBOX_DONE);
        await shell.Find(BAR).FocusInAsync(new FocusEventArgs());

        await ChangeAsync(shell, DailyRoutineView.Finished(TODAY, isSaid: false));

        Assert.Equal(["daily-routine-bar-close"], _elements.FocusedIfLost);
    }

    [Fact]
    public async Task Skip_today_ends_the_bar_also_for_a_routine_that_comes_later()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, INBOX_DONE);
        Answer(DailyRoutineView.NONE);

        await shell.Find("#daily-routine").ClickAsync(new MouseEventArgs());
        await shell.Find("#daily-routine-skip").ClickAsync(new MouseEventArgs());
        shell.WaitForAssertion(() => Assert.Empty(shell.FindAll($"{BAR}, .daily-routine-room")));
        await ChangeAsync(shell, INBOX_DONE);

        Assert.Empty(shell.FindAll(BAR));
    }

    [Fact]
    public async Task Turning_the_routine_off_ends_the_bar()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, INBOX_DONE);

        await ChangeAsync(shell, DailyRoutineView.NONE);

        Assert.Empty(shell.FindAll($"{BAR}, .daily-routine-room"));
    }

    [Fact]
    public async Task Staying_for_unsaved_words_keeps_the_bar_of_the_page()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, INBOX_DONE);

        await PressAndStayAsync(shell, NEXT);
        await GoToAsync(shell, InboxLink.PathOf(InboxView.All, 5));

        Assert.Equal("Step done: Look at the Inbox", shell.Find(STATUS).TextContent);
        Assert.Single(shell.FindAll(BAR));
    }

    [Fact]
    public async Task A_page_opened_by_the_menu_after_staying_for_unsaved_words_has_no_bar()
    {
        Answer(INBOX_DONE);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.Find("#daily-routine").ClickAsync(new MouseEventArgs());

        await PressAndStayAsync(shell, "#daily-routine-step-Inbox");
        await GoToAsync(shell, InboxPage.ROUTE);

        Assert.Empty(shell.FindAll($"{BAR}, .daily-routine-room"));
    }

    [Fact]
    public async Task Leaving_unsaved_words_for_a_step_opens_its_page_with_the_bar()
    {
        Answer(INBOX_DONE);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        IRenderedComponent<LeaveUnsaved> words = Render<LeaveUnsaved>(parameters => parameters.Add(leaving => leaving.IsUnsaved, () => true));
        await shell.Find("#daily-routine").ClickAsync(new MouseEventArgs());
        await shell.Find("#daily-routine-step-Inbox").ClickAsync(new MouseEventArgs());
        await GoToAsync(shell, InboxPage.ROUTE);
        Assert.Empty(shell.FindAll(BAR));

        await words.Find("#leave-unsaved").ClickAsync(new MouseEventArgs());

        Assert.Single(shell.FindAll(BAR));
    }

    [Fact]
    public async Task The_end_of_the_day_ends_the_bar()
    {
        IRenderedComponent<MainLayout> shell = await OpenFromRoutineAsync(DailyRoutineStep.Inbox);
        await ChangeAsync(shell, INBOX_DONE);
        await shell.InvokeAsync(() => Services.GetRequiredService<IOrganisationCalendar>().ReadAsync(CancellationToken.None));

        await shell.InvokeAsync(() => _clock.Advance(TimeSpan.FromDays(1)));
        await shell.InvokeAsync(() => _clock.Advance(TimeSpan.FromMinutes(2)));

        shell.WaitForAssertion(() => Assert.Empty(shell.FindAll($"{BAR}, .daily-routine-room")));
    }

    private static DailyRoutineView Open(params (DailyRoutineStep Step, int LeftCount)[] steps) =>
        DailyRoutineView.Open(steps.Select(step => DailyRoutineStepView.Of(step.Step, step.LeftCount)).ToList(), new DailyRoutineDeadline(new TimeOnly(13, 0), TimeSpan.FromHours(1), null));

    private void Answer(DailyRoutineView routine) => Server.Answer<IDailyRoutineService, DailyRoutineView>(service => service.GetAsync(default), routine);

    /// <summary>Has the routine stand as <paramref name="routine" /> and tells <paramref name="shell" />, as when work of the person changes anywhere.</summary>
    private Task ChangeAsync(IRenderedComponent<MainLayout> shell, DailyRoutineView routine)
    {
        Answer(routine);
        return shell.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id)));
    }

    private Task GoToAsync(IRenderedComponent<MainLayout> shell, string address) => shell.InvokeAsync(() => Navigation.NavigateTo(address));

    /// <summary>Presses <paramref name="link" /> with unsaved words on the page, keeps editing and saves them.</summary>
    private async Task PressAndStayAsync(IRenderedComponent<MainLayout> shell, string link)
    {
        bool isUnsaved = true;
        IRenderedComponent<LeaveUnsaved> words = Render<LeaveUnsaved>(parameters => parameters.Add(leaving => leaving.IsUnsaved, () => isUnsaved));
        string address = shell.Find(link).GetAttribute("href")!;
        await shell.Find(link).ClickAsync(new MouseEventArgs());
        await GoToAsync(shell, address);
        await words.Find("#leave-unsaved-stay").ClickAsync(new MouseEventArgs());
        isUnsaved = false;
    }

    private async Task<IRenderedComponent<MainLayout>> OpenFromRoutineAsync(DailyRoutineStep step)
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await OpenStepAsync(shell, step);
        return shell;
    }

    /// <summary>Opens the page of <paramref name="step" /> from the panel of the ring; the browser follows the link that bUnit only presses.</summary>
    private async Task OpenStepAsync(IRenderedComponent<MainLayout> shell, DailyRoutineStep step)
    {
        await shell.Find("#daily-routine").ClickAsync(new MouseEventArgs());
        IElement link = shell.Find($"#daily-routine-step-{step}");
        string address = link.GetAttribute("href")!;
        await link.ClickAsync(new MouseEventArgs());
        await GoToAsync(shell, address);
    }
}
