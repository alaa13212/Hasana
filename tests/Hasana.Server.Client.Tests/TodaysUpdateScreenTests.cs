using Bunit;
using Hasana.Application.DailyRoutines;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.DailyRoutines;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The box on the Home page in which a person writes what they do today.</summary>
public sealed class TodaysUpdateScreenTests : LocalisedContextBase
{
    private const string TYPED = "Poster\n\nمراجعة الشعار ";

    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static readonly LiveItem OWN = new(LiveItemKind.DailyRoutine, DefaultServerAnswers.ADMIN.Id);

    public static readonly TheoryData<TodaysUpdateView> ENDINGS =
        [TodaysUpdateView.None(TODAY), TodaysUpdateView.Skipped(TODAY), TodaysUpdateView.ReadOnly(SavedOf("Before")), TodaysUpdateView.ToWrite(TODAY.AddDays(1), ["Wednesday"])];

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserClipboard _clipboard = new();

    private IReadOnlyList<TodaysUpdateForm> Saves => Server.Sent<ITodaysUpdateService, TodaysUpdateForm>(service => service.SaveAsync(default!, default));

    public TodaysUpdateScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserClipboard>(_clipboard);
        Answer(TodaysUpdateView.ToWrite(TODAY, ["Poster", "شعار"]));
    }

    [Theory]
    [InlineData("en", "What will you do today?", "Save and copy for Slack", "Today's update is saved", "Saved and copied. Paste it in Slack.")]
    [InlineData("ar", "ماذا ستعمل اليوم؟", "احفظ وانسخ لـ Slack", "تحديث اليوم محفوظ", "حُفظ ونُسخ. الصقه في Slack.")]
    public async Task The_text_begins_from_the_tasks_and_is_saved_copied_and_folded_to_a_line(string code, string title, string save, string saved, string said)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = RenderHome();
        Assert.Equal(title, home.Find("#todays-update-title").TextContent.Trim());
        Assert.Equal("Poster\nشعار", TextIn(home));
        Assert.Equal(save, home.Find("#todays-update button[type=submit]").TextContent.Trim());
        AssertFitsAPhone(home);

        AnswerSaved(TYPED);
        await TypeAsync(home, TYPED);
        await SubmitAsync(home);

        Assert.Equal((TODAY, TYPED), (Assert.Single(Saves).Day, Saves[0].Text));
        Assert.Equal([TYPED], _clipboard.Copied);
        home.WaitForAssertion(() => Assert.Empty(home.FindAll("#todays-update-text")));
        Assert.Equal(saved, home.Find("#todays-update-fold").TextContent.Trim());
        Assert.Equal(said, home.Find("#todays-update-said").TextContent);
        Assert.Contains("todays-update-fold", _elements.FocusedIfLost);
        AssertFitsAPhone(home);
    }

    [Fact]
    public async Task The_saved_text_opens_again_and_can_be_changed_saved_and_copied()
    {
        AnswerSaved(TYPED);
        IRenderedComponent<Home> home = RenderHome();
        Assert.Empty(home.FindAll("#todays-update-text"));
        Assert.Equal("false", home.Find("#todays-update-fold").GetAttribute("aria-expanded"));

        await home.Find("#todays-update-fold").ClickAsync(new MouseEventArgs());
        Assert.Equal(TYPED, TextIn(home));
        await TypeAsync(home, "Changed");
        await SubmitAsync(home);

        Assert.Equal("Changed", Assert.Single(Saves).Text);
        Assert.Equal(["Changed"], _clipboard.Copied);
    }

    [Theory]
    [InlineData("en", "Write one line for each thing you will do today", "Write what you will do today first.")]
    [InlineData("ar", "اكتب سطرًا لكل ما ستعمله اليوم", "اكتب أولًا ما ستعمله اليوم.")]
    public async Task An_empty_box_says_what_to_write_and_is_neither_sent_nor_copied(string code, string placeholder, string refusal)
    {
        UseLanguage(code);
        Answer(TodaysUpdateView.ToWrite(TODAY, []));
        IRenderedComponent<Home> home = RenderHome();
        Assert.Equal(placeholder, home.Find("#todays-update-text").GetAttribute("placeholder"));

        await SubmitAsync(home);

        Assert.Equal(refusal, home.Find("#todays-update-text-refusal").TextContent);
        Assert.Empty(Saves);
        Assert.Empty(_clipboard.Copied);
    }

    [Fact]
    public async Task What_was_typed_stays_when_the_tasks_change_and_an_untouched_box_follows_them()
    {
        IRenderedComponent<Home> home = RenderHome();
        Answer(TodaysUpdateView.ToWrite(TODAY, ["Flyer"]));
        await RaiseAsync(home, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));
        Assert.Equal("Flyer", TextIn(home));

        await TypeAsync(home, TYPED);
        Answer(TodaysUpdateView.ToWrite(TODAY, ["Banner"]));
        await RaiseAsync(home, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal(TYPED, TextIn(home));
    }

    [Fact]
    public async Task Keys_typed_before_the_box_is_left_already_count_as_typed()
    {
        IRenderedComponent<Home> home = RenderHome();
        await home.Find("#todays-update form").TriggerEventAsync("oninput", new ChangeEventArgs { Value = "Po" });

        Answer(TodaysUpdateView.ToWrite(TODAY, ["Banner"]));
        await RaiseAsync(home, new LiveItem(LiveItemKind.MyWork, DefaultServerAnswers.ADMIN.Id));

        Assert.Equal("Poster\nشعار", TextIn(home));
    }

    [Theory]
    [InlineData("en", "Saved, but the browser did not let Hasana copy it.")]
    [InlineData("ar", "حُفظ، لكن المتصفح لم يسمح لـ Hasana بنسخه.")]
    public async Task When_the_browser_does_not_copy_the_saved_text_stays_selected_to_copy_by_hand(string code, string words)
    {
        UseLanguage(code);
        _clipboard.IsBlocked = true;
        IRenderedComponent<Home> home = RenderHome();
        AnswerSaved(TYPED);

        await TypeAsync(home, TYPED);
        await SubmitAsync(home);

        Assert.Single(Saves);
        Assert.StartsWith(words, home.Find("#todays-update-said").TextContent, StringComparison.Ordinal);
        Assert.Equal(TYPED, TextIn(home));
        Assert.Equal(1, _elements.Selections);
        Assert.NotEmpty(home.FindAll("#todays-update-fold"));
    }

    [Fact]
    public async Task A_browser_that_never_answers_whether_it_copied_counts_as_one_that_did_not()
    {
        IRenderedComponent<Home> home = RenderHome();

        await EndCopyingAsync(home, await SubmitSilentlyAsync(home));

        Assert.StartsWith("Saved, but", home.Find("#todays-update-said").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task When_saving_fails_the_page_says_so_and_the_text_stays()
    {
        Server.Refuse<ITodaysUpdateService>(service => service.SaveAsync(default!, default), Refusal.NoConnection);
        IRenderedComponent<Home> home = RenderHome();

        await TypeAsync(home, TYPED);
        await SubmitAsync(home);

        Assert.NotEmpty(home.Find("#todays-update [role=alert]").TextContent);
        Assert.Equal(TYPED, TextIn(home));
        Assert.Empty(home.Find("#todays-update-said").TextContent);
        Assert.Empty(home.FindAll("#todays-update-fold"));
    }

    [Fact]
    public async Task What_is_typed_while_the_text_is_being_saved_stays_open_and_unsaved()
    {
        IRenderedComponent<Home> home = RenderHome();
        TaskCompletionSource<object?> held = Server.Hold<ITodaysUpdateService>(service => service.SaveAsync(default!, default));
        Task submitting = SubmitAsync(home);
        home.WaitForAssertion(() => Assert.Single(Saves));

        await TypeAsync(home, TYPED);
        AnswerSaved("Poster\nشعار");
        await RaiseAsync(home, OWN);
        held.SetResult(null);
        await submitting;

        Assert.Equal(TYPED, TextIn(home));
        Assert.Empty(home.Find("#todays-update-said").TextContent);
    }

    [Fact]
    public async Task A_text_whose_step_was_turned_off_is_only_read_and_copied()
    {
        Answer(TodaysUpdateView.ReadOnly(SavedOf(TYPED)));
        IRenderedComponent<Home> home = RenderHome();

        await home.Find("#todays-update-fold").ClickAsync(new MouseEventArgs());

        Assert.Empty(home.FindAll("#todays-update textarea"));
        Assert.Contains("مراجعة الشعار", home.Find(".todays-update-text").TextContent, StringComparison.Ordinal);
        await home.Find("#todays-update-copy").ClickAsync(new MouseEventArgs());
        Assert.Equal([TYPED], _clipboard.Copied);
    }

    [Theory]
    [MemberData(nameof(ENDINGS))]
    public async Task Unsaved_words_that_can_no_longer_be_saved_stay_to_be_copied_until_the_person_discards_them(TodaysUpdateView ending)
    {
        IRenderedComponent<Home> home = RenderHome();
        await TypeAsync(home, TYPED);
        TextField field = FieldIn(home);
        Answer(ending);
        await RaiseAsync(home, OWN);

        Assert.Same(field, FieldIn(home));
        Assert.Equal(TYPED, TextIn(home));
        Assert.StartsWith("This text cannot be saved now", home.Find("#todays-update-said").TextContent, StringComparison.Ordinal);
        Assert.Empty(home.FindAll("#todays-update [type=submit], #todays-update-fold"));
        Assert.Equal(ending.IsSaved ? 1 : 0, home.FindAll(".todays-update-text").Count);
        AssertFitsAPhone(home);
        await home.Find("#todays-update-copy").ClickAsync(new MouseEventArgs());
        Assert.Equal([TYPED], _clipboard.Copied);

        await home.Find("#todays-update-discard").ClickAsync(new MouseEventArgs());
        Assert.Equal(ending.CanWrite || ending.IsSaved ? 1 : 0, home.FindAll("#todays-update").Count);
        Assert.Equal(ending.IsSaved ? 1 : 0, home.FindAll("#todays-update-fold[aria-expanded=false]").Count);
        Assert.Equal(ending.IsSaved ? "todays-update-fold" : ending.CanWrite ? "todays-update-text" : "create-menu", _elements.FocusedIfLost[^1]);
        if (ending.CanWrite)
            Assert.Equal(ending.Text, TextIn(home));
    }

    [Fact]
    public async Task Without_unsaved_words_the_box_goes_with_Skip_today_and_begins_anew_with_the_day()
    {
        IRenderedComponent<Home> home = RenderHome();
        Answer(TodaysUpdateView.Skipped(TODAY));
        await RaiseAsync(home, OWN);
        Assert.Empty(home.FindAll("#todays-update"));

        Answer(TodaysUpdateView.ToWrite(TODAY.AddDays(1), ["Wednesday"]));
        await RaiseAsync(home, OWN);
        Assert.Equal("Wednesday", TextIn(home));
    }

    [Theory]
    [InlineData("en", "This text cannot be saved now: the day has ended", "Copy", "Discard")]
    [InlineData("ar", "لا يمكن حفظ هذا النص الآن: انتهى اليوم", "نسخ", "تجاهل")]
    public async Task A_save_refused_as_the_day_ends_keeps_the_words_and_says_once_why(string code, string words, string copy, string discard)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = RenderHome();
        await TypeAsync(home, TYPED);
        Server.Refuse<ITodaysUpdateService>(service => service.SaveAsync(default!, default), Refusal.TodaysUpdateClosed);
        Answer(TodaysUpdateView.ToWrite(TODAY.AddDays(1), ["Wednesday"]));

        await SubmitAsync(home);

        Assert.Equal(TYPED, TextIn(home));
        Assert.StartsWith(words, home.Find("#todays-update-said").TextContent, StringComparison.Ordinal);
        Assert.Empty(home.FindAll("#todays-update [role=alert]"));
        Assert.Equal([copy, discard], home.FindAll("#todays-update .form-buttons button").Select(button => button.TextContent.Trim()));
        Assert.Contains("todays-update-copy", _elements.FocusedIfLost);
    }

    [Theory]
    [InlineData("en", "You saved another text meanwhile", "The saved text")]
    [InlineData("ar", "حفظت نصًا آخر في هذه الأثناء", "النص المحفوظ")]
    public async Task A_text_saved_elsewhere_shows_beside_the_unsaved_words_which_replace_it_only_when_saved(string code, string words, string label)
    {
        UseLanguage(code);
        IRenderedComponent<Home> home = RenderHome();
        await TypeAsync(home, TYPED);
        TextField field = FieldIn(home);
        AnswerSaved("From the phone");
        await RaiseAsync(home, OWN);

        Assert.Same(field, FieldIn(home));
        Assert.Equal(TYPED, TextIn(home));
        Assert.StartsWith(words, home.Find("#todays-update-said").TextContent, StringComparison.Ordinal);
        Assert.Equal((label, "From the phone"), (home.Find(".todays-update-other").TextContent, home.Find(".todays-update-text").TextContent.Trim()));
        AssertFitsAPhone(home);

        AnswerSaved(TYPED);
        await SubmitAsync(home);
        Assert.Equal((TYPED, "From the phone"), (Assert.Single(Saves).Text, Saves[0].Over));
        Assert.Empty(home.FindAll(".todays-update-text"));
    }

    [Fact]
    public async Task Discarding_the_unsaved_words_shows_the_text_saved_elsewhere()
    {
        IRenderedComponent<Home> home = RenderHome();
        await TypeAsync(home, TYPED);
        AnswerSaved("From the phone");
        await RaiseAsync(home, OWN);

        await home.Find("#todays-update-discard").ClickAsync(new MouseEventArgs());
        await home.Find("#todays-update-fold").ClickAsync(new MouseEventArgs());

        Assert.Equal("From the phone", TextIn(home));
        Assert.Empty(home.Find("#todays-update-said").TextContent);
    }

    [Fact]
    public async Task A_save_over_a_text_not_seen_yet_keeps_the_words_and_shows_that_text()
    {
        IRenderedComponent<Home> home = RenderHome();
        await TypeAsync(home, TYPED);
        Server.Refuse<ITodaysUpdateService>(service => service.SaveAsync(default!, default), Refusal.TodaysUpdateSavedMeanwhile);
        AnswerSaved("From the phone");

        await SubmitAsync(home);

        Assert.Null(Assert.Single(Saves).Over);
        Assert.Equal(TYPED, TextIn(home));
        Assert.Equal("From the phone", home.Find(".todays-update-text").TextContent.Trim());
        Assert.NotEmpty(home.FindAll("#todays-update [type=submit]"));
    }

    [Fact]
    public async Task Words_typed_on_after_a_save_whose_answer_was_lost_stay_and_are_not_said_to_be_saved_elsewhere()
    {
        Server.Refuse<ITodaysUpdateService>(service => service.SaveAsync(default!, default), Refusal.NoConnection);
        IRenderedComponent<Home> home = RenderHome();
        await SubmitAsync(home);
        await TypeAsync(home, TYPED);

        AnswerSaved("Poster\nشعار");
        await RaiseAsync(home, OWN);

        Assert.Equal(TYPED, TextIn(home));
        Assert.Empty(home.Find("#todays-update-said").TextContent);
    }

    [Fact]
    public async Task A_text_the_person_folds_while_the_browser_copies_stays_folded()
    {
        IRenderedComponent<Home> home = RenderHome();
        Task submitting = await SubmitSilentlyAsync(home);
        await home.Find("#todays-update-fold").ClickAsync(new MouseEventArgs());

        await EndCopyingAsync(home, submitting);

        Assert.Equal("false", home.Find("#todays-update-fold").GetAttribute("aria-expanded"));
        Assert.StartsWith("Saved, but", home.Find("#todays-update-said").TextContent, StringComparison.Ordinal);
        Assert.Equal(0, _elements.Selections);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_text_is_not_selected_once_the_person_moved_the_focus_or_left_while_the_browser_copies(bool hasLeft)
    {
        IRenderedComponent<Home> home = RenderHome();
        Task submitting = await SubmitSilentlyAsync(home);
        _elements.IsFocusMoved = !hasLeft;
        if (hasLeft)
            await home.InvokeAsync(async () => await home.FindComponent<TodaysUpdateBox>().Instance.DisposeAsync());

        await EndCopyingAsync(home, submitting);

        Assert.Equal(0, _elements.Selections);
    }

    [Fact]
    public async Task A_saved_text_can_be_changed_again_soon_after_a_Reminder_hour_moved_later()
    {
        Answer(TodaysUpdateView.ReadOnly(SavedOf(TYPED), TimeSpan.FromMinutes(30)));
        IRenderedComponent<Home> home = RenderHome();
        await home.Find("#todays-update-fold").ClickAsync(new MouseEventArgs());
        Assert.Empty(home.FindAll("#todays-update textarea"));
        AnswerSaved(TYPED);

        await home.InvokeAsync(() => _clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(21)));

        home.WaitForAssertion(() => Assert.Equal(TYPED, TextIn(home)));
    }

    [Fact]
    public async Task The_box_appears_by_itself_soon_after_the_Reminder_hour()
    {
        Answer(TodaysUpdateView.None(TODAY, TimeSpan.FromMinutes(30)));
        IRenderedComponent<Home> home = RenderHome();
        Assert.Empty(home.FindAll("#todays-update"));
        Answer(TodaysUpdateView.ToWrite(TODAY, ["Poster"]));

        await home.InvokeAsync(() => _clock.Advance(TimeSpan.FromMinutes(30) + TimeSpan.FromSeconds(21)));

        home.WaitForAssertion(() => Assert.Equal("Poster", TextIn(home)));
    }

    [Fact]
    public async Task Leaving_the_page_with_a_text_typed_asks_first_but_opening_a_task_on_it_does_not()
    {
        IRenderedComponent<Home> home = RenderHome();
        await TypeAsync(home, TYPED);
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        await home.InvokeAsync(() => navigation.NavigateTo(Home.PathOf(5)));
        Assert.EndsWith(Home.PathOf(5), navigation.Uri, StringComparison.Ordinal);
        await home.InvokeAsync(() => navigation.NavigateTo(MyTasksPage.ROUTE));

        Assert.EndsWith(Home.PathOf(5), navigation.Uri, StringComparison.Ordinal);
        Assert.Contains("todays-update-leave-dialog", _elements.OpenedDialogs);
    }

    private static TodaysUpdate SavedOf(string text) => new() { Day = TODAY, Text = text };

    private static TextField FieldIn(IRenderedComponent<Home> home) => home.FindComponent<TodaysUpdateBox>().FindComponent<TextField>().Instance;

    private static string? TextIn(IRenderedComponent<Home> home) => home.Find("#todays-update-text").GetAttribute("value");

    private static async Task TypeAsync(IRenderedComponent<Home> home, string text)
    {
        await home.Find("#todays-update form").TriggerEventAsync("oninput", new ChangeEventArgs { Value = text });
        await home.Find("#todays-update-text").ChangeAsync(new ChangeEventArgs { Value = text });
    }

    private static Task SubmitAsync(IRenderedComponent<Home> home) => home.Find("#todays-update form").SubmitAsync();

    /// <summary>Saves the text shown, and returns while the browser has not answered whether it copied it.</summary>
    private async Task<Task> SubmitSilentlyAsync(IRenderedComponent<Home> home)
    {
        _clipboard.IsSilent = true;
        AnswerSaved(TextIn(home)!);
        Task submitting = SubmitAsync(home);
        await home.WaitForElementAsync("#todays-update-fold");
        return submitting;
    }

    /// <summary>Has the browser take too long to copy the text that <paramref name="submitting" /> saves.</summary>
    private async Task EndCopyingAsync(IRenderedComponent<Home> home, Task submitting)
    {
        await home.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(3)));
        await submitting;
    }

    private void Answer(TodaysUpdateView update) => Server.Answer<ITodaysUpdateService, TodaysUpdateView>(service => service.GetAsync(default), update);

    private void AnswerSaved(string text) => Answer(TodaysUpdateView.Saved(SavedOf(text)));

    private Task RaiseAsync(IRenderedComponent<Home> home, LiveItem item) => home.InvokeAsync(() => _feed.RaiseAsync(item));

    private IRenderedComponent<Home> RenderHome() => RenderSignedIn<Home>(DefaultServerAnswers.ADMIN);
}
