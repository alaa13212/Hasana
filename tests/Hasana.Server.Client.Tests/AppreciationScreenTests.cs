using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Appreciations;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class AppreciationScreenTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly AppreciationView BY_LINA = new(11, "Lina", Celebration.Trophy, IsOwn: false, "سارة", IsForReader: false);
    private static readonly AppreciationView OWN = new(10, "Omar", Celebration.Flowers, IsOwn: true, "سارة", IsForReader: false);
    private static readonly AppreciationView TO_READER = BY_LINA with { IsForReader = true };
    private static readonly AppreciationsView UNSEEN = new([TO_READER], CanGive: false) { HasUnseen = true };
    private static readonly AppreciationsView NONE_YET = new([], CanGive: true);

    private readonly StubBrowserCelebrations _celebrations = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();

    /// <summary>The tasks whose Appreciations the pane had marked seen.</summary>
    private IReadOnlyList<long> Seen => Server.Sent<IAppreciationService, long>(service => service.SeeAppreciationsAsync(default, default)).ToList();

    public AppreciationScreenTests()
    {
        Services.AddSingleton<IBrowserCelebrations>(_celebrations);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton(TimeProvider.System);
    }

    [Theory]
    [InlineData("en", "Appreciate", "Appreciate this work", "Confetti|Fireworks|Trophy|Gold star|High five|Balloons|Flowers", "For سارة", "You: Fireworks", "Change")]
    [InlineData("ar", "شكر", "اختر طريقة الشكر", "قصاصات ملوّنة|ألعاب نارية|كأس|نجمة ذهبية|كفّك|بالونات|باقة ورد", "إلى سارة", "أنت: ألعاب نارية", "تغيير")]
    public void One_click_in_the_picker_beside_the_like_gives_an_appreciation_and_plays_it(string code, string appreciate, string heading, string names, string caption, string sticker, string change)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = ShowPane(NONE_YET);
        Assert.Equal(appreciate, pane.Find("#task-status-line #appreciate-button").GetAttribute("aria-label"));
        Assert.Empty(WordsOf(pane.Find("#appreciate-button")));
        Assert.Empty(pane.FindAll(".stickers"));

        pane.Find("#appreciate-button").Click();
        Assert.Equal(heading, pane.Find("#appreciate-heading").TextContent);
        Assert.Equal(names.Split('|'), pane.FindAll(".celebration-pick").Select(WordsOf));
        Assert.Empty(pane.FindAll("#appreciate-take-back"));
        AssertFitsAPhone(pane);
        Answer(new AppreciationsView([OWN with { Celebration = Celebration.Fireworks }], CanGive: true));
        pane.Find("#appreciate-fireworks").Click();

        AppreciationForm sent = Assert.Single(Server.Sent<IAppreciationService, AppreciationForm>(service => service.GiveAppreciationAsync(default!, default)));
        Assert.Equal((TASK, Celebration.Fireworks), (sent.TaskId, sent.Celebration));
        Assert.Equal([Celebration.Fireworks], _celebrations.Played);
        Assert.Equal(caption, WordsOf(pane.Find("#task-celebration")));
        Assert.Empty(pane.FindAll(".celebration-pick"));
        Assert.Equal(sticker, NameOf(pane, "#appreciation-10"));
        Assert.Equal(change, WordsOf(pane.Find(".stickers #appreciate-button")));
        Assert.Equal("appreciate-button", _elements.Focused[^1]);
        AssertFitsAPhone(pane);

        _celebrations.End();
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("canvas, .celebration-caption")));
    }

    [Theory]
    [InlineData("en", "Take back")]
    [InlineData("ar", "سحب الشكر")]
    public void The_picker_marks_ones_own_which_is_changed_or_taken_back(string code, string takeBack)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([BY_LINA, OWN], CanGive: true));

        pane.Find("#appreciate-button").Click();
        Assert.Equal("appreciate-flowers", Assert.Single(pane.FindAll(".celebration-pick[aria-pressed=true]")).Id);
        pane.Find("#appreciate-balloons").Click();
        Assert.Equal(Celebration.Balloons, Assert.Single(Server.Sent<IAppreciationService, AppreciationForm>(service => service.ChangeAppreciationAsync(default!, default))).Celebration);
        Assert.Equal([Celebration.Balloons], _celebrations.Played);

        pane.Find("#appreciate-button").Click();
        Assert.Equal(takeBack, WordsOf(pane.Find("#appreciate-take-back")));
        Answer(new AppreciationsView([BY_LINA], CanGive: true));
        pane.Find("#appreciate-take-back").Click();

        Assert.Single(Server.CallsTo<IAppreciationService>(service => service.TakeBackAppreciationAsync(default, default)));
        Assert.Single(_celebrations.Played);
        Assert.Empty(pane.FindAll("#appreciation-10"));
    }

    [Theory]
    [InlineData("en", "Lina: Trophy", "From Lina to سارة", "From Lina")]
    [InlineData("ar", "Lina: كأس", "من Lina إلى سارة", "من Lina")]
    public void Clicking_a_sticker_plays_it_again_and_says_who_gave_it_to_whom(string code, string name, string toAnother, string toReader)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([BY_LINA], CanGive: false));
        Assert.Equal(name, NameOf(pane, "#appreciation-11"));

        pane.Find("#appreciation-11").Click();
        Assert.Equal(toAnother, WordsOf(pane.Find("#task-celebration")));
        IRenderedComponent<TaskPane> own = ShowPane(new AppreciationsView([BY_LINA with { IsForReader = true }], CanGive: false));
        own.Find("#appreciation-11").Click();
        Assert.Equal(toReader, WordsOf(own.Find("#task-celebration")));

        Assert.Equal([Celebration.Trophy, Celebration.Trophy], _celebrations.Played);
        Assert.Empty(Server.CallsTo<IAppreciationService>(service => service.GiveAppreciationAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "+6 more", "Show fewer")]
    [InlineData("ar", "+6 أخرى", "عرض أقل")]
    public void Five_show_with_ones_own_among_them_and_the_rest_unfold(string code, string more, string fewer)
    {
        UseLanguage(code);
        List<AppreciationView> given = Enumerable.Range(1, 10).Select(number => BY_LINA with { PersonId = 100 + number, Name = $"P{number}" }).Append(OWN).ToList();
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView(given, CanGive: true));

        Assert.Equal(["101", "102", "103", "104", "10"], Stickers());
        Assert.Equal(more, WordsOf(pane.Find("#more-appreciations")));
        AssertFitsAPhone(pane);

        pane.Find("#more-appreciations").Click();
        Assert.Equal(11, Stickers().Count);
        Assert.Equal((fewer, "true"), (WordsOf(pane.Find("#more-appreciations")), pane.Find("#more-appreciations").GetAttribute("aria-expanded")));

        pane.Find("#more-appreciations").Click();
        Assert.Equal(5, Stickers().Count);

        IReadOnlyList<string> Stickers() => pane.FindAll("[id^=appreciation-]:not(.sticker-tip)").Select(sticker => sticker.Id!["appreciation-".Length..]).ToList();
    }

    [Fact]
    public void Who_may_give_none_sees_the_stickers_and_no_button()
    {
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([BY_LINA], CanGive: false));

        Assert.Single(pane.FindAll(".sticker"));
        Assert.Empty(pane.FindAll("#appreciate-button, #take-back-appreciation"));
        Assert.Empty(ShowPane(AppreciationsView.NONE).FindAll(".sticker, #appreciate-button"));
    }

    [Theory]
    [InlineData("en", "Take back")]
    [InlineData("ar", "سحب الشكر")]
    public void The_assignee_who_gave_one_before_may_only_take_it_back(string code, string takeBack)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([OWN], CanGive: false));
        Assert.Empty(pane.FindAll("#appreciate-button"));
        Assert.Equal(takeBack, WordsOf(pane.Find("#take-back-appreciation")));

        Answer(AppreciationsView.NONE);
        pane.Find("#take-back-appreciation").Click();

        Assert.Single(Server.CallsTo<IAppreciationService>(service => service.TakeBackAppreciationAsync(default, default)));
        Assert.Empty(pane.FindAll(".sticker"));
        Assert.Equal(TaskPane.CLOSE_ID, _elements.Focused[^1]);
    }

    [Fact]
    public async Task Nothing_plays_when_a_task_is_completed_or_another_person_gives_one()
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL);
        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK)));
        Assert.Empty(pane.FindAll("#appreciate-button"));

        Answer(NONE_YET);
        pane.Find("#pane-complete").Click();
        Assert.Single(pane.FindAll("#appreciate-button"));
        Answer(new AppreciationsView([BY_LINA], CanGive: true));
        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        Assert.Single(pane.FindAll("#appreciation-11"));
        Assert.Empty(_celebrations.Played);
    }

    [Fact]
    public void A_refused_one_says_why_and_is_taken_back()
    {
        IRenderedComponent<TaskPane> pane = ShowPane(NONE_YET);
        TaskCompletionSource<object?> giving = Server.Hold<IAppreciationService>(service => service.GiveAppreciationAsync(default!, default));

        pane.Find("#appreciate-button").Click();
        pane.Find("#appreciate-trophy").Click();
        Assert.Equal([Celebration.Trophy], _celebrations.Played);
        Assert.Single(pane.FindAll("button[id^=appreciation-]"));
        giving.SetException(new RefusedException(Refusal.TaskNotAppreciable));

        pane.WaitForAssertion(() => Assert.Equal("Only a task closed as Done or Approved can be appreciated.", pane.Find("#task-status-line [role=alert]").TextContent));
        Assert.Empty(pane.FindAll("button[id^=appreciation-]"));
    }

    [Fact]
    public void Focus_returns_to_the_picker_when_the_celebration_already_given_is_picked_again()
    {
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([OWN], CanGive: true));

        pane.Find("#appreciate-button").Click();
        pane.Find("#appreciate-flowers").Click();

        Assert.Equal("appreciate-button", Assert.Single(_elements.Focused));
    }

    [Fact]
    public void Focus_returns_to_the_picker_as_it_closes_and_again_once_the_pick_is_refused()
    {
        IRenderedComponent<TaskPane> pane = ShowPane(NONE_YET);
        TaskCompletionSource<object?> saving = Server.Hold<IAppreciationService>(service => service.GiveAppreciationAsync(default!, default));

        pane.Find("#appreciate-button").Click();
        pane.Find("#appreciate-trophy").Click();
        Assert.Equal(["appreciate-button"], _elements.Focused);
        saving.SetException(new RefusedException(Refusal.TaskNotAppreciable));

        pane.WaitForAssertion(() => Assert.Equal(["appreciate-button", "appreciate-button"], _elements.Focused));
    }

    [Fact]
    public void A_helper_that_fails_leaves_nothing_over_the_pane()
    {
        UseBrowser(TimeProvider.System).Fail();
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([BY_LINA], CanGive: true));

        pane.Find("#appreciation-11").Click();

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("canvas, .celebration-caption")));
    }

    [Fact]
    public async Task A_helper_that_never_answers_leaves_the_pane_after_a_while()
    {
        FakeTimeProvider clock = new();
        UseBrowser(clock);
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([BY_LINA], CanGive: true));

        pane.Find("#appreciation-11").Click();
        Assert.Single(pane.FindAll(".celebration-caption"));
        await pane.InvokeAsync(() => clock.Advance(TimeSpan.FromSeconds(3)));

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("canvas, .celebration-caption")));
    }

    [Fact]
    public void One_for_a_task_without_an_assignee_plays_without_a_name()
    {
        IRenderedComponent<TaskPane> pane = ShowPane(NONE_YET, assignee: null);

        pane.Find("#appreciate-button").Click();
        pane.Find("#appreciate-trophy").Click();

        Assert.Single(pane.FindAll("#task-celebration canvas"));
        Assert.Empty(pane.FindAll(".celebration-caption"));
    }

    [Fact]
    public void Another_celebration_takes_the_place_of_the_one_that_plays()
    {
        IRenderedComponent<TaskPane> pane = ShowPane(new AppreciationsView([BY_LINA, OWN], CanGive: true));

        pane.Find("#appreciation-11").Click();
        pane.Find("#appreciation-10").Click();

        Assert.Equal([Celebration.Trophy, Celebration.Flowers], _celebrations.Played);
        Assert.Equal("For سارة", WordsOf(pane.Find("#task-celebration")));
    }

    [Theory]
    [InlineData("en", 1, "From P1")]
    [InlineData("en", 2, "From P1 and P2")]
    [InlineData("en", 3, "From P1, P2 and P3")]
    [InlineData("en", 11, "From P1, P2 and 9 others")]
    [InlineData("ar", 1, "من P1")]
    [InlineData("ar", 3, "من P1 وP2 وP3")]
    [InlineData("ar", 11, "من P1 وP2 و9 أشخاص آخرين")]
    public void Those_the_assignee_has_not_seen_play_once_together_and_name_their_givers(string code, int count, string caption)
    {
        UseLanguage(code);
        AnswerUnseen(Enumerable.Range(1, count).Select(number => TO_READER with { PersonId = 100 + number, Name = $"P{number}", Celebration = (Celebration)(number % 2) }).ToArray());

        IRenderedComponent<TaskPane> pane = ShowPane(UNSEEN);

        pane.WaitForAssertion(() => Assert.Equal(caption, WordsOf(pane.Find("#task-celebration"))));
        Assert.Equal([TASK], Seen);
        Assert.Equal((1, Math.Min(count, 2)), (_celebrations.Playings, _celebrations.Played.Count));
        pane.Render();
        Assert.Single(Seen);
    }

    [Fact]
    public async Task One_given_while_the_assignee_has_the_task_open_plays_right_away()
    {
        IRenderedComponent<TaskPane> pane = ShowPane(AppreciationsView.NONE);
        Assert.Empty(Seen);

        AnswerUnseen(TO_READER);
        Answer(UNSEEN);
        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        pane.WaitForAssertion(() => Assert.Equal([Celebration.Trophy], _celebrations.Played));

        AnswerUnseen(TO_READER with { PersonId = 13, Celebration = Celebration.Balloons });
        Answer(UNSEEN with { CanGive = false });
        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        pane.WaitForAssertion(() => Assert.Equal([Celebration.Trophy, Celebration.Balloons], _celebrations.Played));
    }

    [Fact]
    public async Task In_a_hidden_tab_they_wait_until_it_is_looked_at_again()
    {
        TaskCompletionSource shown = new();
        _celebrations.Shown = shown.Task;
        AnswerUnseen(TO_READER);
        IRenderedComponent<TaskPane> pane = ShowPane(UNSEEN);
        Assert.Empty(Seen);

        await pane.InvokeAsync(shown.SetResult);

        pane.WaitForAssertion(() => Assert.Equal([Celebration.Trophy], _celebrations.Played));
        Assert.Single(Seen);
    }

    [Fact]
    public async Task One_taken_back_while_the_tab_was_hidden_does_not_play()
    {
        TaskCompletionSource shown = new();
        _celebrations.Shown = shown.Task;
        AnswerUnseen(TO_READER);
        IRenderedComponent<TaskPane> pane = ShowPane(UNSEEN);
        Answer(AppreciationsView.NONE);
        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        await pane.InvokeAsync(shown.SetResult);

        Assert.Empty(Seen);
        Assert.Empty(_celebrations.Played);
    }

    [Fact]
    public void Nothing_plays_when_another_device_played_them_first_or_the_server_refuses()
    {
        ShowPane(UNSEEN);
        Assert.Single(Seen);
        Server.Hold<IAppreciationService>(service => service.SeeAppreciationsAsync(default, default)).SetException(new RefusedException(Refusal.UnknownTask));

        IRenderedComponent<TaskPane> refused = ShowPane(UNSEEN);

        Assert.Equal(2, Seen.Count);
        Assert.Single(refused.FindAll("#appreciation-11"));
        Assert.Empty(refused.FindAll("#task-status-line [role=alert]"));
        Assert.Empty(_celebrations.Played);
    }

    [Fact]
    public void They_are_marked_seen_though_the_browser_cannot_play()
    {
        UseBrowser(TimeProvider.System).Fail();
        AnswerUnseen(TO_READER);

        IRenderedComponent<TaskPane> pane = ShowPane(UNSEEN);

        pane.WaitForAssertion(() => Assert.Single(Seen));
        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("canvas, .celebration-caption")));
    }

    /// <summary>Plays celebrations as the app does, by the time of <paramref name="clock" />, and gives what answers the loading of the module, which waits until then.</summary>
    private StubModuleLoading UseBrowser(TimeProvider clock)
    {
        StubModuleLoading loading = new();
        JSInterop.AddInvocationHandler(loading);
        Services.AddSingleton(new ServiceCollection().AddServerClient().AddSingleton(JSInterop.JSRuntime).AddSingleton(clock).BuildServiceProvider().GetRequiredService<IBrowserCelebrations>());
        return loading;
    }

    private static string WordsOf(IElement element) => string.Join(' ', element.TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>What a screen reader calls the sticker <paramref name="selector" /> finds.</summary>
    private static string NameOf(IRenderedComponent<TaskPane> pane, string selector) => WordsOf(pane.Find($"#{pane.Find(selector).GetAttribute("aria-labelledby")}"));

    private IRenderedComponent<TaskPane> ShowPane(AppreciationsView appreciations) => ShowPane(appreciations, new PersonSummary(12, "سارة", "sara@alnoor.example"));

    private IRenderedComponent<TaskPane> ShowPane(AppreciationsView appreciations, PersonSummary? assignee)
    {
        Answer(appreciations, assignee);
        return WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK)));
    }

    private void AnswerUnseen(params AppreciationView[] unseen) => Server.Answer<IAppreciationService, IReadOnlyList<AppreciationView>>(service => service.SeeAppreciationsAsync(default, default), unseen);

    private void Answer(AppreciationsView appreciations, PersonSummary? assignee = null) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.Done, Assignee = assignee, Appreciations = appreciations });
}
