using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Server.Client.Tests.Extensions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Activity;
using Hasana.Domain.WizardRounds;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Viewing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Answering a Wizard round in the Attachment viewer, reading its answers, and its card on the task.</summary>
public sealed class WizardScreenTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const long ROUND_FILE = 1;

    private static readonly PersonSummary HUDA = new(7, "Huda Karim", "huda@alnoor.example");
    private static readonly PersonSummary SARA = new(8, "Sara Nasser", "sara@alnoor.example");

    private static readonly WizardRound ROUND = WizardFileReader.Read("""
        { "config": { "title": "Checkout" }, "questions": [
          { "id": "hero", "section": "Look", "title": "أي بطل؟", "question": "Which hero?", "recommend": "Blue", "because": "It is calm.", "options": ["Blue", "Red"],
            "links": [{ "label": "Drawings", "url": "https://art.example/1" }, { "label": "Trick", "url": "javascript:alert(1)" }],
            "followups": [{ "id": "shade", "when": ["Blue"], "title": "Shade", "options": ["Light", "Dark"] }] },
          { "id": "size", "section": "Look", "title": "Size", "type": "number", "min": 1, "max": 9000, "unit": "GB", "recommend": 4500, "skip": false },
          { "id": "themes", "section": "Sound", "title": "Themes", "type": "batch", "because": "They sound alike.", "options": ["Keep", "Drop"], "items": [{ "id": "intro", "label": "Intro" }, { "id": "end", "label": "End" }] }
        ] }
        """).Round!;

    private static readonly WizardRound LAUNCH = WizardFileReader.Read("""
        { "config": { "title": "Launch" }, "questions": [
          { "id": "fixes", "section": "Work", "title": "Fixes", "type": "rank", "recommend": ["Mail", "Tax", "سلة"], "options": [{ "label": "Tax", "text": "On orders abroad" }, "Mail", "سلة"],
            "detail": [{ "kind": "quote", "src": "Memo", "text": "<script>alert(1)</script>" }, { "kind": "code", "src": "a.js", "text": "<b>1</b>" }, { "kind": "stake", "text": "A year" }, { "kind": "note", "text": "All block" },
                       { "kind": "table", "title": "Costs", "columns": ["Fix", "Days"], "rows": [["<img src=x>", 2]] },
                       { "kind": "image", "src": "data:image/png;base64,iVBORw0KGgo=", "text": "The cart" }, { "kind": "image", "src": "https://art.example/1.png", "text": "Another" }] },
          { "id": "name", "section": "Work", "title": "Name", "type": "bracket", "recommend": "C", "options": ["A", "B", "C", "D"],
            "extra": [{ "label": "Names", "blocks": [{ "kind": "text", "text": "Long" }] }, { "blocks": [{ "kind": "table", "columns": ["Name"], "rows": [["A"]] }] }] },
          { "id": "last", "section": "Work", "title": "Last", "options": ["Yes"] }
        ] }
        """).Round!;

    private static readonly WizardRoundSummary CHECKOUT = new(ROUND_FILE, "Checkout") { Total = 3 };

    private readonly StubBrowserViewer _browser = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserDragging _dragging = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    public WizardScreenTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        Services.AddSingleton<IBrowserViewer>(_browser);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("en", "0 of 3", "Finish", "Skip", "Next")]
    [InlineData("ar", "0 من 3", "إنهاء", "تخطٍّ", "التالي")]
    public async Task A_round_asks_one_question_at_a_time_and_picking_a_whole_answer_moves_on(string code, string count, string finish, string skip, string next)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        Assert.Equal((count, finish, skip), (TextOf(viewer, "#wizard-count"), TextOf(viewer, "#wizard-finish"), TextOf(viewer, "#wizard-next")));
        Assert.Equal("أي بطل؟", TextOf(viewer, "#wizard-title"));
        Assert.Equal("auto", viewer.Find("#wizard-title bdi").GetAttribute("dir"));
        Assert.Equal(["https://art.example/1"], viewer.FindAll(".wizard-links a").Select(link => link.GetAttribute("href")));
        AssertFitsAPhone(viewer);

        viewer.Find("#wizard-question-option-1").Click();
        Assert.Equal("أي بطل؟", TextOf(viewer, "#wizard-title"));
        viewer.Find("#wizard-question-1-option-2").Click();

        Assert.Equal(("Size", next), (TextOf(viewer, "#wizard-title"), TextOf(viewer, "#wizard-next")));
        Assert.Contains("wizard-title", _elements.Focused);
        Assert.Contains("is-answered", viewer.Find("#wizard-go-1").ClassList);
        Assert.Equal([new WizardReply("hero") { Choice = "Blue" }, new WizardReply("shade") { Choice = "Dark" }], Sent());
    }

    [Theory]
    [InlineData("en", "Open", "4,500 GB")]
    [InlineData("ar", "بلا إجابة", "4,500 GB")]
    public async Task A_slider_stands_unanswered_until_it_is_moved_or_settled_and_keeps_the_typed_number_with_it(string code, string open, string spoken)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-go-2").Click();
        Assert.Equal(("1", "9000", "1", "1", open), ReadSlider());
        Assert.Contains("is-unset", viewer.Find("#wizard-question-number-slider").ClassList);

        viewer.Find("#wizard-question-number-slider").Input("4500");
        await PauseAsync(viewer);

        Assert.Equal([new WizardReply("size") { Number = 4500 }], Sent());
        Assert.Equal("4500", viewer.Find("#wizard-question-number").GetAttribute("value"));
        Assert.Equal(("1", "9000", "1", "4500", spoken), ReadSlider());
        Assert.DoesNotContain("is-unset", viewer.Find("#wizard-question-number-slider").ClassList);

        viewer.Find("#wizard-question-clear").Click();
        viewer.Find("#wizard-question-number-slider").KeyDown(" ");
        await PauseAsync(viewer);
        Assert.Equal(1, Sent()[^1].Number);

        viewer.Find("#wizard-question-number").Input("7");
        viewer.Find("#wizard-question-number").KeyDown("Enter");
        Assert.Equal("step", viewer.Find("#wizard-go-3").GetAttribute("aria-current"));
        return;

        (string?, string?, string?, string?, string?) ReadSlider()
        {
            IElement slider = viewer.Find("#wizard-question-number-slider");
            return (slider.GetAttribute("min"), slider.GetAttribute("max"), slider.GetAttribute("step"), slider.GetAttribute("value"), slider.GetAttribute("aria-valuetext"));
        }
    }

    [Fact]
    public async Task A_number_is_read_in_Arabic_digits_and_one_out_of_range_is_not_sent()
    {
        UseLanguage("ar");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-go-2").Click();

        viewer.Find("#wizard-question-number").Input("٩٠٠١");
        await PauseAsync(viewer);
        Assert.Equal("true", viewer.Find("#wizard-question-number").GetAttribute("aria-invalid"));
        Assert.Empty(Sent());

        viewer.Find("#wizard-question-number").Input("٥");
        await PauseAsync(viewer);
        Assert.Equal([new WizardReply("size") { Number = 5 }], Sent());
        Assert.Null(viewer.Find("#wizard-question-number").GetAttribute("aria-invalid"));
    }

    [Fact]
    public async Task Typed_words_are_saved_once_the_typing_pauses_or_the_question_is_left()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();

        viewer.Find("#wizard-question-typed").Input("Gre");
        viewer.Find("#wizard-question-typed").Input("Green");
        Assert.Empty(Sent());
        await PauseAsync(viewer);
        Assert.Equal([new WizardReply("hero") { Typed = "Green" }], Sent());

        viewer.Find("#wizard-question-note-add").Click();
        viewer.Find("#wizard-question-note").Input("Like grass");
        await viewer.InvokeAsync(() => _browser.Actions.Close());
        viewer.WaitForAssertion(() => Assert.Equal(new WizardReply("hero") { Typed = "Green", Note = "Like grass" }, Sent()[^1]));
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public async Task Leaving_with_an_answer_that_cannot_be_saved_asks_first(string code, string asks)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        Assert.False(viewer.Find("[data-viewer-form]:has(#leave-unsaved-dialog)").HasAttribute("data-viewer-held"));
        Server.Fault<IWizardRoundService>(service => service.AnswerAsync(default!, default), new HttpRequestException("Offline"));
        viewer.Find("#wizard-question-option-2").Click();
        Assert.True(viewer.Find("[data-viewer-form]:has(#leave-unsaved-dialog)").HasAttribute("data-viewer-held"));

        viewer.Find("#viewer-close").Click();
        await viewer.InvokeAsync(() => _browser.PressEscapeAsync(isHeld: true));
        Assert.True(_browser.IsShown);
        Assert.Equal(["leave-unsaved-dialog", "leave-unsaved-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, TextOf(viewer, "#leave-unsaved-dialog-title"));

        viewer.Find("#leave-unsaved").Click();
        Assert.False(_browser.IsShown);
    }

    [Fact]
    public async Task Leaving_right_after_typing_saves_and_asks_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-question-typed").Input("Green");

        viewer.Find("#viewer-close").Click();

        Assert.False(_browser.IsShown);
        Assert.Empty(_elements.OpenedDialogs);
        Assert.Equal([new WizardReply("hero") { Typed = "Green" }], Sent());
    }

    [Fact]
    public async Task An_answer_that_was_not_saved_is_sent_again_by_itself_once_the_server_is_back()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        Server.Fault<IWizardRoundService>(service => service.AnswerAsync(default!, default), new HttpRequestException("Offline"));
        viewer.Find("#wizard-question-option-2").Click();
        await viewer.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(6)));
        Assert.Single(viewer.FindAll("#wizard-not-saved"));

        Server.Answer<IWizardRoundService>(service => service.AnswerAsync(default!, default));
        await viewer.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(6)));

        viewer.WaitForAssertion(() => Assert.Empty(viewer.FindAll("#wizard-not-saved")));
        Assert.Equal(3, Sent().Count);
        await viewer.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(60)));
        Assert.Equal(3, Sent().Count);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task An_answer_the_server_refuses_gives_way_to_the_one_it_holds_and_stops_finishing(string code)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-go-2").Click();
        viewer.Find("#wizard-question-number").Input("5");
        await PauseAsync(viewer);
        Server.Refuse<IWizardRoundService>(service => service.AnswerAsync(default!, default), Refusal.InvalidWizardAnswer);
        viewer.Find("#wizard-question-number").Input("7");
        viewer.Find("#wizard-finish").Click();

        viewer.WaitForAssertion(() => Assert.Equal(Services.GetRequiredService<IStringLocalizer<Strings>>()[$"{nameof(Refusal)}{nameof(Refusal.InvalidWizardAnswer)}"].Value, TextOf(viewer, "#wizard-round > .alert")));
        Assert.Equal("5", viewer.Find("#wizard-question-number").GetAttribute("value"));
        Assert.Empty(Server.CallsTo<IWizardRoundService>(service => service.FinishAsync(0, default)));

        viewer.Find("#wizard-go-1").Click();
        viewer.Find("#wizard-question-option-2").Click();
        Assert.DoesNotContain("is-answered", viewer.Find("#wizard-go-1").ClassList);
    }

    [Theory]
    [InlineData("en", "Why: They sound alike.", "Use the recommended 4,500 GB", "From 1 to 9,000")]
    [InlineData("ar", "They sound alike.", "4,500 GB", "9,000")]
    public async Task A_table_shows_why_and_takes_a_note_of_its_own_and_numbers_are_grouped(string code, string why, string recommended, string range)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-go-2").Click();
        Assert.Contains(recommended, Plain("#wizard-question-recommended"));
        Assert.Contains(range, Plain("#wizard-question-number-hint"));
        viewer.Find("#wizard-question-recommended").Click();
        Assert.Equal("wizard-question-number", _elements.Focused[^1]);
        Assert.Equal([new WizardReply("size") { Number = 4500 }], Sent());

        viewer.Find("#wizard-go-3").Click();
        Assert.Contains(why, Plain(".wizard-because"));
        viewer.Find("#wizard-question-note-add").Click();
        viewer.Find("#wizard-question-note").Input("All but one");
        await PauseAsync(viewer);
        Assert.Equal(new WizardReply("themes") { Note = "All but one" }, Sent()[^1]);
        AssertFitsAPhone(viewer);

        string Plain(string selector) => WithoutIsolates(TextOf(viewer, selector));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_question_and_its_follow_up_name_their_controls_apart_and_the_end_offers_to_finish_once(string code)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-question-option-1").Click();
        viewer.Find("#wizard-question-1-option-1").Click();
        viewer.Find("#wizard-go-1").Click();

        foreach (string selector in new[] { "textarea", ".wizard-extras button" })
        {
            List<string> names = viewer.FindAll($"#wizard-question {selector}").Select(NameOf).ToList();
            Assert.Equal(names.Count, names.Distinct().Count());
            Assert.Equal(names.Count / 2, names.Count(name => name.Contains("Shade")));
        }

        viewer.Find("#wizard-go-review").Click();
        Assert.Empty(viewer.FindAll("#wizard-finish"));
        Assert.Single(viewer.FindAll("#wizard-finish-here"));

        string NameOf(IElement element) => element.GetAttribute("aria-label")
                                           ?? string.Join(' ', element.GetAttribute("aria-labelledby")!.Split(' ').Select(id => viewer.Find($"#{id}").TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Your last answer is not saved yet.")]
    [InlineData("ar", "لم تُحفظ إجابتك الأخيرة بعد.")]
    public async Task An_answer_the_server_does_not_get_stays_on_the_screen_and_is_sent_again(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        Server.Fault<IWizardRoundService>(service => service.AnswerAsync(default!, default), new HttpRequestException("Offline"));
        viewer.Find("#wizard-question-option-2").Click();
        viewer.WaitForAssertion(() => Assert.Contains(words, viewer.Find("#wizard-not-saved").TextContent));

        await viewer.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        Assert.Contains("is-answered", viewer.Find("#wizard-go-1").ClassList);

        Server.Answer<IWizardRoundService>(service => service.AnswerAsync(default!, default));
        viewer.Find("#wizard-try-again").Click();
        viewer.WaitForAssertion(() => Assert.Empty(viewer.FindAll("#wizard-not-saved")));
        Assert.Equal(new WizardReply("hero") { Choice = "Red" }, Sent()[^1]);
    }

    [Fact]
    public async Task A_row_is_picked_and_taken_back_and_the_last_open_one_moves_on_to_the_end()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-go-3").Click();

        viewer.Find("#wizard-question-line-1-option-1").Click();
        Assert.Equal("true", viewer.Find("#wizard-question-line-1-option-1").GetAttribute("aria-pressed"));
        viewer.Find("#wizard-question-line-1-option-1").Click();
        Assert.Equal("false", viewer.Find("#wizard-question-line-1-option-1").GetAttribute("aria-pressed"));
        viewer.Find("#wizard-question-line-1-option-2").Click();
        viewer.Find("#wizard-question-line-2-option-1").Click();

        Assert.Equal("These questions are still open", TextOf(viewer, "#wizard-title"));
        Assert.Equal(["أي بطل؟", "Size"], viewer.FindAll("#wizard-open li").Select(item => item.TextContent.Trim()));
        AssertFitsAPhone(viewer);
    }

    [Theory]
    [InlineData("en", "Your answers are finished", "Finish again")]
    [InlineData("ar", "أنهيت إجاباتك", "إنهاء من جديد")]
    public async Task Finishing_with_open_questions_ends_on_the_finished_answers_and_a_change_offers_it_again(string code, string finished, string again)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        AnswerFile([], Mine(DefaultServerAnswers.POSTED));

        viewer.Find("#wizard-finish").Click();

        viewer.WaitForAssertion(() => Assert.Equal(finished, TextOf(viewer, "#wizard-title")));
        Assert.Single(Server.CallsTo<IWizardRoundService>(service => service.FinishAsync(0, default)));
        Assert.Empty(viewer.FindAll("#wizard-finish"));

        viewer.Find("#wizard-go-1").Click();
        viewer.Find("#wizard-question-option-2").Click();
        Assert.Equal(again, TextOf(viewer, "#wizard-finish"));
    }

    [Fact]
    public async Task Finishing_that_fails_says_so_and_can_be_tried_again()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        Server.Fault<IWizardRoundService, long>(service => service.FinishAsync(0, default), new HttpRequestException("Offline"));

        viewer.Find("#wizard-finish").Click();

        viewer.WaitForAssertion(() => Assert.Contains("could not be finished", viewer.Find("#wizard-not-saved").TextContent));
        Server.Answer<IWizardRoundService, long>(service => service.FinishAsync(0, default), 2L);
        viewer.Find("#wizard-try-again").Click();
        viewer.WaitForAssertion(() => Assert.Empty(viewer.FindAll("#wizard-not-saved")));
    }

    [Fact]
    public async Task Answers_given_on_another_device_show_without_overwriting_words_being_typed()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-question-typed").Input("Gre");
        AnswerFile([new WizardReply("hero") { Choice = "Red" }, new WizardReply("size") { Number = 3 }], Mine(null));

        await viewer.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        viewer.WaitForAssertion(() => Assert.Equal("2 of 3", TextOf(viewer, "#wizard-count")));
        Assert.Equal("Gre", viewer.Find("#wizard-question-typed").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Question 2: a ranking needs 2 to 10 options, so the file shows as code.")]
    [InlineData("ar", "السؤال 2: يحتاج سؤال الترتيب إلى ما بين خيارين و10 خيارات، لذا يُعرض الملف شيفرةً.")]
    public async Task A_file_that_is_no_round_shows_as_code_with_the_reason(string code, string reason)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(null, null, new WizardProblem(WizardProblemKind.WrongRanking, 2)));

        Assert.Equal(reason, TextOf(viewer, "#viewer-notice"));
        Assert.Single(viewer.FindAll("#viewer-text [data-line]"));
        Assert.Empty(viewer.FindAll("#viewer-wizard-view"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Every_reason_has_its_words(string code)
    {
        UseLanguage(code);
        IStringLocalizer<Strings> localizer = Services.GetRequiredService<IStringLocalizer<Strings>>();
        Assert.All(Enum.GetValues<WizardProblemKind>(), kind => Assert.False(localizer[$"{nameof(WizardProblemKind)}{kind}"].ResourceNotFound));
    }

    [Fact]
    public async Task Any_other_JSON_file_shows_as_code_without_a_reason_and_one_that_cannot_be_asked_about_says_so()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(null, null, null));
        Assert.Empty(viewer.FindAll("#viewer-notice"));
        Assert.Single(viewer.FindAll("#viewer-text [data-line]"));

        Server.Fault<IWizardRoundService, WizardFileView>(service => service.GetFileAsync(0, default), new HttpRequestException("Offline"));
        await viewer.InvokeAsync(() => _browser.Actions.Close());
        await viewer.InvokeAsync(() => _browser.Actions.Open(ROUND_FILE));
        viewer.WaitForAssertion(() => Assert.Equal("Hasana could not check whether this file holds questions, so it shows as code.", TextOf(viewer, "#viewer-notice")));
        Assert.Single(viewer.FindAll("#viewer-text [data-line]"));
    }

    [Theory]
    [InlineData("en", "Answers from Huda Karim", "Answers from an unknown person", "Open")]
    [InlineData("ar", "إجابات Huda Karim", "إجابات من شخص غير معروف", "بلا إجابة")]
    public async Task An_answers_file_is_read_with_whose_it_is_and_switches_to_its_code(string code, string from, string unknown, string open)
    {
        UseLanguage(code);
        WizardReading reading = new("Checkout", [
            new WizardReadAnswer("Hero", WizardAnswerState.Answered) { Section = "Look", Words = "Blue", Note = "Calm", FollowUps = [new WizardReadAnswer("Unused", WizardAnswerState.NotNeeded)] },
            new WizardReadAnswer("Size", WizardAnswerState.Open),
            new WizardReadAnswer("Themes", WizardAnswerState.Table) { Lines = [new WizardReadLine("Intro", "Keep", "Short"), new WizardReadLine("End", "", "")] },
        ]);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(null, reading, null) { AnsweredBy = HUDA, AnsweredAt = DefaultServerAnswers.POSTED });

        Assert.Contains(from, TextOf(viewer, "#wizard-from"));
        Assert.Equal(["Blue", "Keep"], viewer.FindAll(".wizard-read-words").Select(words => words.TextContent));
        Assert.Equal([open, open], viewer.FindAll(".wizard-read-open").Select(words => words.TextContent));
        Assert.DoesNotContain("Unused", viewer.Markup);
        AssertFitsAPhone(viewer);

        viewer.Find("#viewer-wizard-view-Code").Change(true);
        Assert.Single(viewer.FindAll("#viewer-text [data-line]"));
        viewer.Find("#viewer-wizard-view-Readable").Change(true);
        Assert.Single(viewer.FindAll("#wizard-answers"));

        Server.Answer<IWizardRoundService, WizardFileView>(service => service.GetFileAsync(0, default), new WizardFileView(null, reading, null));
        await viewer.InvokeAsync(() => _browser.Actions.Close());
        await viewer.InvokeAsync(() => _browser.Actions.Open(ROUND_FILE));
        Assert.Contains(unknown, TextOf(viewer, "#wizard-from"));
    }

    [Theory]
    [InlineData("en", "Keep this order", "Mail is now 2 of 3", "Move down: Tax")]
    [InlineData("ar", "اعتماد هذا الترتيب", "Mail الآن في المرتبة 2 من 3", "نقل لأسفل: Tax")]
    public async Task A_ranking_starts_as_recommended_and_moves_by_dragging_buttons_and_arrow_keys(string code, string keep, string moved, string down)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(LAUNCH, null, null));
        Assert.Equal(["Mail", "Tax", "سلة"], Order());
        Assert.Equal(keep, TextOf(viewer, "#wizard-question-keep"));
        Assert.Equal(down, WithoutIsolates(viewer.Find("#wizard-question-rank-1-down").GetAttribute("aria-label")!));
        Assert.True(viewer.Find("#wizard-question-rank-2-up").HasAttribute("disabled"));
        AssertFitsAPhone(viewer);

        viewer.Find("#wizard-question-rank-2-handle").KeyDown("ArrowUp");
        Assert.Empty(Sent());
        viewer.Find("#wizard-question-rank-2-handle").KeyDown("ArrowDown");
        Assert.Equal(["Tax", "Mail", "سلة"], Order());
        Assert.Equal(moved, WithoutIsolates(TextOf(viewer, "#wizard-question-moved")));
        Assert.Equal("wizard-question-rank-2-handle", _elements.Focused[^1]);

        viewer.Find("#wizard-question-rank-2-down").Click();
        Assert.Equal(["Tax", "سلة", "Mail"], Order());
        Assert.Equal("wizard-question-rank-2-up", _elements.Focused[^1]);
        await viewer.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(2, null, 1)));
        Assert.Equal(["Mail", "Tax", "سلة"], Order());

        Assert.Equal([["Tax", "Mail", "سلة"], ["Tax", "سلة", "Mail"], ["Mail", "Tax", "سلة"]], Sent().Select(reply => reply.Order!));
        Assert.Contains("is-answered", viewer.Find("#wizard-go-1").ClassList);
        Assert.Equal("Fixes", TextOf(viewer, "#wizard-title"));
        Assert.Empty(viewer.FindAll("#wizard-question-keep"));

        List<string> Order() => viewer.FindAll(".wizard-rank .wizard-option-label > bdi").Select(label => label.TextContent).ToList();
    }

    [Fact]
    public async Task Keeping_the_order_that_shows_answers_a_ranking_and_moves_on_and_the_recommended_one_can_be_taken_back_up()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(LAUNCH, null, null));
        viewer.Find("#wizard-question-keep").Click();
        Assert.Equal("Name", TextOf(viewer, "#wizard-title"));

        viewer.Find("#wizard-go-1").Click();
        viewer.Find("#wizard-question-rank-1-up").Click();
        viewer.Find("#wizard-question-recommended").Click();
        Assert.Empty(viewer.FindAll("#wizard-question-recommended"));
        Assert.Equal("wizard-question-rank-2-handle", _elements.Focused[^1]);
        viewer.Find("#wizard-question-clear").Click();
        Assert.Equal("wizard-title", _elements.Focused[^1]);

        string[] recommended = ["Mail", "Tax", "سلة"];
        Assert.Equal([recommended, ["Tax", "Mail", "سلة"], recommended, null], Sent().Select(reply => reply.Order));
    }

    [Theory]
    [InlineData("en", "Pick the better one. Match 1 of 3, round 1 of 2", "Winner: C", "Round 2: C won over B")]
    [InlineData("ar", "اختر الأفضل. المواجهة 1 من 3، الجولة 1 من 2", "الفائز: C", "الجولة 2: فاز C على B")]
    public async Task A_bracket_goes_match_by_match_until_one_is_left_and_the_last_pick_can_be_taken_back(string code, string match, string winner, string final)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(LAUNCH, null, null));
        viewer.Find("#wizard-go-2").Click();
        Assert.Equal(match, TextOf(viewer, "#wizard-question-match"));
        AssertFitsAPhone(viewer);

        viewer.Find("#wizard-question-first").Click();
        viewer.Find("#wizard-question-undo").Click();
        viewer.Find("#wizard-question-second").Click();
        Assert.Single(viewer.FindAll("#wizard-question-first .badge"));
        viewer.Find("#wizard-question-first").Click();
        Assert.Equal("Name", TextOf(viewer, "#wizard-title"));
        viewer.Find("#wizard-question-second").Click();

        Assert.Equal("Last", TextOf(viewer, "#wizard-title"));
        Assert.Equal([["A"], [], ["B"], ["B", "C"], ["B", "C", "C"]], Sent().Select(reply => reply.Winners));
        Assert.Equal([null, null, null, null, "C"], Sent().Select(reply => reply.Choice));
        viewer.Find("#wizard-go-2").Click();
        Assert.Equal(winner, TextOf(viewer, "#wizard-question-match"));
        Assert.Empty(viewer.FindAll("#wizard-question-first"));
        Assert.Equal(final, viewer.FindAll(".wizard-matches li")[^1].TextContent);
    }

    [Theory]
    [InlineData("en", "At stake", "More details")]
    [InlineData("ar", "ما على المحك", "تفاصيل أخرى")]
    public async Task Evidence_shows_as_words_and_only_a_picture_in_the_file_is_drawn(string code, string stake, string more)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(LAUNCH, null, null) { IsClosed = true });

        Assert.Equal(("<script>alert(1)</script>", "<b>1</b>", stake), (TextOf(viewer, ".wizard-quote blockquote"), TextOf(viewer, ".wizard-code pre"), TextOf(viewer, ".wizard-stake .wizard-source")));
        Assert.Equal("ltr", viewer.Find(".wizard-code pre").GetAttribute("dir"));
        Assert.Equal(["<img src=x>", "2"], viewer.FindAll(".wizard-table td").Select(cell => cell.TextContent));
        IElement picture = Assert.Single(viewer.FindAll("#wizard-question img"));
        Assert.Equal(("data:image/png;base64,iVBORw0KGgo=", "The cart"), (picture.GetAttribute("src"), picture.GetAttribute("alt")));
        Assert.Contains(viewer.FindAll("#wizard-question a"), link => link.GetAttribute("href") == "https://art.example/1.png" && link.TextContent == "Another");
        Assert.Empty(viewer.FindAll("#wizard-question script, .drag-handle, #wizard-question-keep"));
        AssertFitsAPhone(viewer);

        viewer.Find("#wizard-go-2").Click();
        IReadOnlyList<IElement> popups = viewer.FindAll(".wizard-popups button");
        Assert.Equal(["Names", more], popups.Select(button => button.TextContent.Trim()));
        Assert.All(popups, button => Assert.Null(button.Closest("fieldset")));
        string dialog = $"#{popups[0].GetAttribute("commandfor")}";
        Assert.DoesNotContain("Long", viewer.Find(dialog).TextContent);
        popups[0].Click();
        Assert.Contains("Long", viewer.Find(dialog).TextContent);
        Assert.Empty(viewer.FindAll(".wizard-popup .wizard-table"));
        AssertFitsAPhone(viewer);
    }

    [Theory]
    [InlineData("en", "More details", "Table", "Picture")]
    [InlineData("ar", "تفاصيل أخرى", "جدول", "صورة")]
    public async Task Popups_tables_and_pictures_without_words_are_named_by_their_question_and_numbered(string code, string more, string table, string picture)
    {
        UseLanguage(code);
        const string tableBlock = """{ "kind": "table", "columns": ["Name"], "rows": [["A"]] }""";
        const string pictureBlock = """{ "kind": "image", "src": "data:image/png;base64,iVBORw0KGgo=" }""";
        WizardRound round = WizardFileReader.Read($$"""
            { "config": { "title": "Launch" }, "questions": [
              { "id": "a", "section": "S", "title": "سلة", "options": ["Yes"], "detail": [{{tableBlock}}, {{pictureBlock}}, {{pictureBlock}}],
                "extra": [{ "blocks": [{{tableBlock}}] }, { "label": "Costs", "blocks": [{{tableBlock}}] }, { "blocks": [{{tableBlock}}] }] },
              { "id": "b", "section": "S", "title": "Mail", "options": ["Yes"], "detail": [{{tableBlock}}, {{pictureBlock}}], "extra": { "blocks": [{{tableBlock}}] } }
            ] }
            """).Round!;
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(round, null, null));

        Assert.Equal([$"{more} 1", "Costs", $"{more} 2"], viewer.FindAll(".wizard-popups button").Select(button => button.TextContent.Trim()));
        Assert.Equal([$"{more} 1: سلة", null, $"{more} 2: سلة"], NamesOf(".wizard-popups button", "aria-label"));
        Assert.Equal($"{more} 2: سلة", WithoutIsolates(TextOf(viewer, "#wizard-question-popup-3-dialog-title")));
        Assert.Equal([$"{picture} 1: سلة", $"{picture} 2: سلة"], NamesOf(".wizard-picture img", "alt"));
        viewer.Find("#wizard-question-popup-3").Click();
        Assert.Equal([$"{table} 1: سلة", $"{table} 4: سلة"], NamesOf(".wizard-table", "aria-label"));

        viewer.Find("#wizard-go-2").Click();
        Assert.Equal([$"{more}: Mail"], NamesOf(".wizard-popups button", "aria-label"));
        Assert.Equal([$"{table} 1: Mail"], NamesOf(".wizard-table", "aria-label"));
        Assert.Equal([$"{picture}: Mail"], NamesOf(".wizard-picture img", "alt"));

        IEnumerable<string?> NamesOf(string selector, string attribute) => viewer.FindAll(selector).Select(element => element.GetAttribute(attribute) is { } name ? WithoutIsolates(name) : null);
    }

    [Theory]
    [InlineData("en", "In order, best first", "Winner: C", "Round 1: C won over D")]
    [InlineData("ar", "بالترتيب، والأفضل أولًا", "الفائز: C", "الجولة 1: فاز C على D")]
    public async Task Answers_read_back_say_the_order_and_the_winner_in_words(string code, string order, string winner, string match)
    {
        UseLanguage(code);
        WizardReading reading = new("Launch", [
            new WizardReadAnswer("Fixes", WizardAnswerState.Ranked) { Order = ["Mail", "Tax"] },
            new WizardReadAnswer("Name", WizardAnswerState.Answered) { Words = "C", Matches = [new WizardMatch(1, "C", "D", "C")] },
            new WizardReadAnswer("Half", WizardAnswerState.Open) { Matches = [new WizardMatch(1, "C", "D", "C")] },
        ]);

        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(null, reading, null));

        Assert.Equal(order, TextOf(viewer, ".wizard-read .wizard-context"));
        Assert.Equal(["Mail", "Tax"], viewer.FindAll("ol.wizard-read-order li").Select(item => item.TextContent));
        Assert.Equal([winner], viewer.FindAll(".wizard-read-words").Select(words => words.TextContent));
        Assert.Equal([match, match], viewer.FindAll(".wizard-matches li").Select(item => item.TextContent));
        Assert.Single(viewer.FindAll(".wizard-read-open"));
        AssertFitsAPhone(viewer);
    }

    [Theory]
    [InlineData("en", "Answered by an agent")]
    [InlineData("ar", "أجاب عنه وكيل")]
    public async Task What_an_agent_answered_is_marked_until_the_person_changes_it(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(ROUND, null, null)
        {
            Replies = [new WizardReply("hero") { Choice = "Blue", IsByAgent = true }, new WizardReply("shade") { Choice = "Dark", IsByAgent = true }, new WizardReply("size") { Number = 5 },
                       new WizardReply("themes", "end") { Choice = "Keep", IsByAgent = true }],
        });
        viewer.Find("#wizard-go-1").Click();
        Assert.Equal([$"[bot]{words}", $"[bot]{words}"], Marks());
        Assert.Equal("ltr", viewer.Find("#wizard-question-bot bdi").GetAttribute("dir"));

        viewer.Find("#wizard-question-option-1").Click();
        viewer.Find("#wizard-go-1").Click();
        Assert.Single(viewer.FindAll("#wizard-question-bot"));
        viewer.Find("#wizard-question-option-2").Click();
        viewer.Find("#wizard-go-1").Click();
        Assert.Empty(viewer.FindAll("#wizard-question-bot"));
        viewer.Find("#wizard-go-2").Click();
        Assert.Empty(Marks());

        viewer.Find("#wizard-go-3").Click();
        Assert.Single(viewer.FindAll("#wizard-question-line-2-bot"));
        viewer.Find("#wizard-question-line-2-note-add").Click();
        viewer.Find("#wizard-question-line-2-note").Input("Short");
        await PauseAsync(viewer);
        Assert.Empty(Marks());
        AssertFitsAPhone(viewer);

        IEnumerable<string> Marks() => viewer.FindAll(".bot-mark").Select(mark => mark.TextContent);
    }

    [Theory]
    [InlineData("en", "Answered by an agent", "Finished by an agent")]
    [InlineData("ar", "أجاب عنه وكيل", "أنهاه وكيل")]
    public async Task Finished_answers_and_the_card_mark_what_an_agent_did(string code, string answered, string finished)
    {
        UseLanguage(code);
        WizardReading reading = new("Checkout", [
            new WizardReadAnswer("Hero", WizardAnswerState.Answered) { Words = "Blue", IsByAgent = true, FollowUps = [new WizardReadAnswer("Shade", WizardAnswerState.Open)] },
            new WizardReadAnswer("Themes", WizardAnswerState.Table) { Lines = [new WizardReadLine("Intro", "Keep", ""), new WizardReadLine("End", "Drop", "") { IsByAgent = true }] },
        ]);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(null, reading, null) { AnsweredBy = HUDA with { Name = "Huda Karim[bot]" }, AnsweredAt = DefaultServerAnswers.POSTED });

        Assert.Equal([$"Hero [bot]{answered}", "Shade", "Themes"], viewer.FindAll(".wizard-read-title").Select(title => title.TextContent.Trim()));
        Assert.Equal(["Intro", $"End [bot]{answered}"], viewer.FindAll(".wizard-read-lines dt").Select(line => line.TextContent.Trim()));

        IRenderedComponent<TaskPane> pane = ShowTask(new WizardProgress(SARA) { Answered = 3, FinishedAt = DefaultServerAnswers.POSTED, FileId = 3, IsFinishedByAgent = true }, Asked(HUDA));
        Assert.Equal($"[bot]{finished}", Assert.Single(pane.FindAll(".wizard-person .bot-mark")).TextContent);
    }

    [Fact]
    public async Task The_switch_to_the_code_keeps_the_question_that_was_open()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-go-2").Click();

        viewer.Find("#viewer-wizard-view-Code").Change(true);
        Assert.Single(viewer.FindAll("#viewer-text [data-line]"));
        viewer.Find("#viewer-wizard-view-Readable").Change(true);

        Assert.Equal("Size", TextOf(viewer, "#wizard-title"));
    }

    [Theory]
    [InlineData("en", "3 questions", "Answer", "Continue", "Change answers", "Finished", "1 finished")]
    [InlineData("ar", "3 أسئلة", "الإجابة", "متابعة", "تعديل الإجابات", "انتهى", "أنهى شخص واحد")]
    public void A_finished_round_folds_to_one_line_on_the_task_and_opens_to_everyone_who_began(string code, string questions, string answer, string goOn, string change, string finished, string count)
    {
        UseLanguage(code);
        WizardProgress huda = new(HUDA) { Answered = 2, FinishedAt = DefaultServerAnswers.POSTED, FileId = 2 };
        IRenderedComponent<TaskPane> pane = ShowTask(huda);

        IElement card = pane.Find("#wizard-round-1");
        Assert.DoesNotContain("Huda Karim", card.TextContent);
        Assert.Equal(count, TextOf(pane, "#wizard-round-1 .wizard-finished"));
        AssertFitsAPhone(pane);
        pane.Find("#wizard-fold-1").Click();
        card = pane.Find("#wizard-round-1");
        Assert.Contains(questions, card.TextContent);
        Assert.Contains("Huda Karim", card.TextContent);
        Assert.Equal((answer, finished), (TextOf(pane, "#wizard-answer-1"), TextOf(pane, "#wizard-round-1 .wizard-person button")));
        AssertFitsAPhone(pane);

        List<long> opened = new();
        Services.GetRequiredService<IViewerRequests>().Requested += KeepOpened;
        pane.Find("#wizard-answer-1").Click();
        pane.Find("#wizard-round-1 .wizard-person button").Click();
        Assert.Equal([ROUND_FILE, 2], opened);

        Assert.Equal(goOn, TextOf(ShowTask(huda, Mine(null)), "#wizard-answer-1"));
        Assert.Equal(change, TextOf(ShowTask(huda, Mine(DefaultServerAnswers.POSTED)), "#wizard-answer-1"));

        IRenderedComponent<TaskPane> begun = ShowTask(Mine(null));
        Assert.Empty(begun.FindAll("#wizard-fold-1"));
        Assert.Contains("Huda Karim", begun.Find("#wizard-round-1").TextContent);

        void KeepOpened(object? sender, long id) => opened.Add(id);
    }

    [Theory]
    [InlineData("en", "Asked to answer", "Close questions", "Closed", "Reopen questions")]
    [InlineData("ar", "المطلوب منهم الإجابة", "إغلاق الأسئلة", "مغلقة", "إعادة فتح الأسئلة")]
    public void Whoever_may_change_the_task_changes_who_is_asked_and_closes_and_reopens_the_round(string code, string asked, string close, string closed, string reopen)
    {
        UseLanguage(code);
        Server.Answer<ITeamService, IReadOnlyList<PersonSummary>>(service => service.GetPeopleAsync(default), [HUDA, SARA]);
        IRenderedComponent<TaskPane> pane = ShowTask(CHECKOUT with { CanChange = true, People = [Asked(HUDA)] });
        Assert.Contains("Checkout", pane.Find("#wizard-ask-1").GetAttribute("aria-label"));
        pane.Find("#wizard-ask-1").Click();
        Assert.Equal(asked, pane.Find("#wizard-ask-1-options").GetAttribute("aria-label"));
        Assert.Equal(["Huda Karim"], pane.FindAll("#wizard-ask-1-options .picker-option.is-current .truncate").Select(person => person.TextContent.Trim()));
        AssertFitsAPhone(pane);
        pane.FindAll("#wizard-ask-1-options .picker-option").Single(option => option.TextContent.Contains(SARA.Name, StringComparison.Ordinal)).Click();
        pane.FindAll("#wizard-ask-1-options .picker-option").Single(option => option.TextContent.Contains(HUDA.Name, StringComparison.Ordinal)).Click();

        pane.WaitForAssertion(() => Assert.Equal(2, Server.Sent<IWizardRoundService, WizardAskForm>(service => service.ChangeAskedAsync(default!, default)).Count));
        IReadOnlyList<WizardAskForm> sent = Server.Sent<IWizardRoundService, WizardAskForm>(service => service.ChangeAskedAsync(default!, default));
        Assert.All(sent, form => Assert.Equal(ROUND_FILE, form.AttachmentId));
        Assert.Equal([(SARA.Id, 0), (HUDA.Id, 1)], sent.Select(form => (Assert.Single(form.PersonIds.Concat(form.RemovedPersonIds)), form.RemovedPersonIds.Count)));
        pane.Find("#wizard-ask-1").Click();

        Assert.Equal(close, TextOf(pane, "#wizard-close-1"));
        AnswerRound(CHECKOUT with { CanChange = true, IsClosed = true, People = [Asked(HUDA)] });
        pane.Find("#wizard-close-1").Click();
        Assert.Single(Server.CallsTo<IWizardRoundService>(service => service.CloseAsync(0, default)));
        pane.WaitForAssertion(() => Assert.Equal(closed, TextOf(pane, "#wizard-closed-1")));
        Assert.Empty(pane.FindAll("#wizard-answer-1, #wizard-reopen-1, #wizard-round-1 .wizard-person"));

        pane.Find("#wizard-fold-1").Click();
        Assert.Equal(reopen, TextOf(pane, "#wizard-reopen-1"));
        Assert.Empty(pane.FindAll("#wizard-ask-1"));
        AssertFitsAPhone(pane);
        pane.Find("#wizard-reopen-1").Click();
        Assert.Single(Server.CallsTo<IWizardRoundService>(service => service.ReopenAsync(0, default)));
    }

    [Theory]
    [InlineData("en", "Its 3 questions leave the task for everyone.", "2 people have begun answering.", "Close questions")]
    [InlineData("ar", "فيه 3 أسئلة تختفي من المهمة لدى الجميع.", "بدأ شخصان الإجابة.", "إغلاق الأسئلة")]
    public void Removing_the_file_of_a_round_says_what_goes_with_it_and_points_to_closing_it(string code, string questions, string answerers, string close)
    {
        UseLanguage(code);
        WizardRoundSummary round = CHECKOUT with { CanChange = true, People = [new WizardProgress(HUDA).Begun(true), new WizardProgress(SARA).Begun(true)] };
        IRenderedComponent<TaskPane> pane = ShowTask(round);

        pane.Find("#remove-task-files-1").Click();

        string words = TextOf(pane, "#remove-task-files-1-question");
        Assert.Contains(questions, words, StringComparison.Ordinal);
        Assert.Contains(answerers, words, StringComparison.Ordinal);
        Assert.Contains(close, words, StringComparison.Ordinal);
        AssertFitsAPhone(pane);

        IRenderedComponent<TaskPane> closed = ShowTask(round with { IsClosed = true, People = [] });
        closed.Find("#remove-task-files-1").Click();
        Assert.Contains(questions, TextOf(closed, "#remove-task-files-1-question"), StringComparison.Ordinal);
        Assert.DoesNotContain(close, TextOf(closed, "#remove-task-files-1-question"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", false, "If it holds questions, they leave the task for everyone.")]
    [InlineData("en", true, "If it holds questions, they leave the task for everyone.")]
    [InlineData("ar", false, "إن كان فيه أسئلة، فستختفي من المهمة لدى الجميع.")]
    [InlineData("ar", true, "إن كان فيه أسئلة، فستختفي من المهمة لدى الجميع.")]
    public void The_file_of_a_round_says_it_may_hold_questions_and_is_removed_while_they_cannot_be_read(string code, bool isRefused, string words)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = ShowTask(CHECKOUT);
        if (isRefused)
            Server.Refuse<IWizardRoundService, IReadOnlyList<WizardRoundSummary>>(service => service.GetRoundsAsync(0, default), Refusal.UnknownTask);
        else
            Server.Hold<IWizardRoundService, IReadOnlyList<WizardRoundSummary>>(service => service.GetRoundsAsync(0, default));

        pane.Find("#remove-task-files-1").Click();
        Assert.Equal(words, TextOf(pane, "#remove-task-files-1-round"));
        pane.Find("#remove-task-files-1-confirm").Click();

        Assert.Single(Server.CallsTo<IAttachmentService>(service => service.RemoveAsync(0, default)));
    }

    [Fact]
    public void The_file_that_turns_out_to_hold_no_round_says_nothing_of_questions()
    {
        UseLanguage("en");
        IRenderedComponent<TaskPane> pane = ShowTask(CHECKOUT);
        Server.Answer<IWizardRoundService, IReadOnlyList<WizardRoundSummary>>(service => service.GetRoundsAsync(0, default), []);

        pane.Find("#remove-task-files-1").Click();

        Assert.Empty(pane.FindAll("#remove-task-files-1-round"));
    }

    [Fact]
    public void A_person_asked_shows_at_once_and_goes_with_the_reason_when_that_is_refused()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, IReadOnlyList<PersonSummary>>(service => service.GetPeopleAsync(default), [HUDA, SARA]);
        TaskCompletionSource<object?> answer = Server.Hold<IWizardRoundService>(service => service.ChangeAskedAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowTask(CHECKOUT with { CanChange = true });

        pane.SearchFor("wizard-ask-1", "Sara");
        pane.Find("#wizard-ask-1-search").KeyDown("Enter");
        pane.WaitForAssertion(() => Assert.Contains(SARA.Name, pane.Find("#wizard-round-1").TextContent, StringComparison.Ordinal));
        pane.Find("#wizard-ask-1").Click();

        answer.SetException(new RefusedException(Refusal.WizardRoundClosed));

        pane.WaitForAssertion(() => Assert.DoesNotContain(SARA.Name, pane.Find("#wizard-round-1").TextContent, StringComparison.Ordinal));
        Assert.NotEmpty(pane.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_refused_change_of_a_round_says_why(string code)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = ShowTask(CHECKOUT with { CanChange = true });
        Server.Refuse<IWizardRoundService>(service => service.CloseAsync(0, default), Refusal.WizardRoundClosed);

        pane.Find("#wizard-close-1").Click();

        string words = Services.GetRequiredService<IStringLocalizer<Strings>>()[$"{nameof(Refusal)}{nameof(Refusal.WizardRoundClosed)}"].Value;
        pane.WaitForAssertion(() => Assert.Contains(pane.FindAll("[role=alert]"), alert => alert.TextContent.Contains(words, StringComparison.Ordinal)));
    }

    [Fact]
    public void A_round_folds_once_everyone_asked_has_finished_and_a_reader_gets_no_way_to_change_it()
    {
        UseLanguage("en");
        WizardProgress finished = Asked(HUDA) with { Answered = 3, FinishedAt = DefaultServerAnswers.POSTED, FileId = 2 };

        IRenderedComponent<TaskPane> waiting = ShowTask(finished, Asked(SARA));
        Assert.Empty(waiting.FindAll("#wizard-fold-1, #wizard-ask-1-open, #wizard-close-1"));
        Assert.Equal(["Huda Karim", "Sara Nasser"], waiting.FindAll("#wizard-round-1 .wizard-person-name").Select(name => name.TextContent.Trim()));

        IRenderedComponent<TaskPane> done = ShowTask(finished, new WizardProgress(SARA) { Answered = 1 });
        Assert.Single(done.FindAll("#wizard-fold-1"));
        Assert.Empty(done.FindAll("#wizard-round-1 .wizard-person"));
    }

    [Theory]
    [InlineData("en", "These questions are closed, so answers can no longer be given or changed.", "Next")]
    [InlineData("ar", "هذه الأسئلة مغلقة، فلم يعد بالإمكان الإجابة عنها أو تعديل إجاباتها.", "التالي")]
    public async Task A_closed_round_shows_its_questions_and_takes_no_answers(string code, string words, string next)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(ROUND, null, null) { IsClosed = true });

        Assert.Equal(words, TextOf(viewer, "#wizard-closed"));
        Assert.Equal(next, TextOf(viewer, "#wizard-next"));
        Assert.True(viewer.Find(".wizard-given").HasAttribute("disabled"));
        Assert.Empty(viewer.FindAll("#wizard-finish"));
        AssertFitsAPhone(viewer);
        viewer.Find("#wizard-go-review").Click();
        Assert.Empty(viewer.FindAll("#wizard-finish-here"));
    }

    [Theory]
    [InlineData("en", ActivityKind.WizardRoundAdded, "added the questions “Checkout”")]
    [InlineData("en", ActivityKind.WizardRoundAsked, "asked Huda Karim to answer “Checkout”")]
    [InlineData("en", ActivityKind.WizardRoundAskWithdrawn, "no longer asks Huda Karim to answer “Checkout”")]
    [InlineData("en", ActivityKind.WizardRoundClosed, "closed the questions “Checkout”")]
    [InlineData("en", ActivityKind.WizardRoundReopened, "reopened the questions “Checkout”")]
    [InlineData("en", ActivityKind.WizardRoundFinished, "finished answering “Checkout”")]
    [InlineData("ar", ActivityKind.WizardRoundAdded, "أضاف الأسئلة «Checkout»")]
    [InlineData("ar", ActivityKind.WizardRoundAsked, "طلب من Huda Karim الإجابة عن «Checkout»")]
    [InlineData("ar", ActivityKind.WizardRoundAskWithdrawn, "لم يعد يطلب من Huda Karim الإجابة عن «Checkout»")]
    [InlineData("ar", ActivityKind.WizardRoundClosed, "أغلق الأسئلة «Checkout»")]
    [InlineData("ar", ActivityKind.WizardRoundReopened, "أعاد فتح الأسئلة «Checkout»")]
    [InlineData("ar", ActivityKind.WizardRoundFinished, "أنهى الإجابة عن «Checkout»")]
    public void The_history_tells_what_happened_to_a_round(string code, ActivityKind kind, string words)
    {
        UseLanguage(code);
        bool isWithdrawn = kind == ActivityKind.WizardRoundAskWithdrawn;
        ActivityView entry = new(HUDA.AsActor(), DefaultServerAnswers.POSTED, kind, isWithdrawn ? "Checkout" : null, isWithdrawn ? null : "Checkout", HUDA);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry, entry));

        Assert.Contains(words, System.Text.RegularExpressions.Regex.Replace(sentence.Markup, "<[^>]+>", string.Empty));
    }

    private static string TextOf<TComponent>(IRenderedComponent<TComponent> screen, string selector) where TComponent : Microsoft.AspNetCore.Components.IComponent => screen.Find(selector).TextContent.Trim();

    private static string WithoutIsolates(string text) => string.Concat(text.Where(character => character is not ('\u2066' or '\u2067' or '\u2068' or '\u2069')));

    /// <summary>The reader's own progress, finished at <paramref name="finishedAt" /> or not yet.</summary>
    private static WizardProgress Mine(DateTimeOffset? finishedAt) => new(HUDA) { Answered = 1, IsMine = true, FinishedAt = finishedAt, FileId = finishedAt is null ? null : 2 };

    private IReadOnlyList<WizardReply> Sent() => Server.Sent<IWizardRoundService, WizardAnswerForm>(service => service.AnswerAsync(default!, default)).Select(form => form.ToReply()).ToList();

    private void AnswerFile(IReadOnlyList<WizardReply> replies, WizardProgress mine) =>
        Server.Answer<IWizardRoundService, WizardFileView>(service => service.GetFileAsync(0, default), new WizardFileView(ROUND, null, null) { Replies = replies, Mine = mine });

    /// <summary>Lets the pause after typing pass.</summary>
    private Task PauseAsync(IRenderedComponent<AttachmentViewer> viewer) => viewer.InvokeAsync(() => _clock.Advance(TimeSpan.FromSeconds(1)));

    /// <summary>Opens a JSON file that is <paramref name="view" />, the round when null.</summary>
    private async Task<IRenderedComponent<AttachmentViewer>> OpenAsync(WizardFileView? view = null)
    {
        AttachmentView file = new(ROUND_FILE, "checkout.json", null, 2048, false, HUDA, DefaultServerAnswers.POSTED);
        Server.Answer<IAttachmentService, AttachmentRun>(service => service.GetRunAsync(0, default), new AttachmentRun([file], TASK, null, null, false));
        Server.Answer<IWizardRoundService, WizardFileView>(service => service.GetFileAsync(0, default), view ?? new WizardFileView(ROUND, null, null));
        Server.Answer<IAttachmentTextService, AttachmentText>(service => service.GetTextAsync(0, default), new AttachmentText(AttachmentTextState.Shown, "<div data-line=\"1\">{}</div>", Source: "{}"));
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>();
        await viewer.InvokeAsync(() => _browser.Actions.Open(ROUND_FILE));
        return viewer;
    }

    private static WizardProgress Asked(PersonSummary person) => new(person) { IsAsked = true };

    private void AnswerRound(WizardRoundSummary round) => Server.Answer<IWizardRoundService, IReadOnlyList<WizardRoundSummary>>(service => service.GetRoundsAsync(0, default), [round]);

    private IRenderedComponent<TaskPane> ShowTask(params WizardProgress[] people) => ShowTask(CHECKOUT with { People = people });

    private IRenderedComponent<TaskPane> ShowTask(WizardRoundSummary round)
    {
        AttachmentView file = new(ROUND_FILE, "checkout.json", null, 2048, false, HUDA, DefaultServerAnswers.POSTED, CanRemove: true);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Attachments = [file] });
        AnswerRound(round);
        return WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK)));
    }
}
