using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Application.WizardRounds;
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

    private static readonly WizardRound ROUND = WizardFileReader.Read("""
        { "config": { "title": "Checkout" }, "questions": [
          { "id": "hero", "section": "Look", "title": "أي بطل؟", "question": "Which hero?", "recommend": "Blue", "because": "It is calm.", "options": ["Blue", "Red"],
            "links": [{ "label": "Drawings", "url": "https://art.example/1" }, { "label": "Trick", "url": "javascript:alert(1)" }],
            "followups": [{ "id": "shade", "when": ["Blue"], "title": "Shade", "options": ["Light", "Dark"] }] },
          { "id": "size", "section": "Look", "title": "Size", "type": "number", "min": 1, "max": 9, "unit": "GB", "recommend": 4, "skip": false },
          { "id": "themes", "section": "Sound", "title": "Themes", "type": "batch", "options": ["Keep", "Drop"], "items": [{ "id": "intro", "label": "Intro" }, { "id": "end", "label": "End" }] }
        ] }
        """).Round!;

    private readonly StubBrowserViewer _browser = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    public WizardScreenTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        Services.AddSingleton<IBrowserViewer>(_browser);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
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

    [Fact]
    public async Task A_number_is_read_in_Arabic_digits_and_one_out_of_range_is_not_sent()
    {
        UseLanguage("ar");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync();
        viewer.Find("#wizard-go-2").Click();

        viewer.Find("#wizard-question-number").Input("١٢");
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
    [InlineData("en", "Question 2: rankings do not show in Hasana, so the file shows as code.")]
    [InlineData("ar", "السؤال 2: لا تعرض حسنة أسئلة الترتيب، لذا يُعرض الملف شيفرةً.")]
    public async Task A_file_that_is_no_round_shows_as_code_with_the_reason(string code, string reason)
    {
        UseLanguage(code);
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(null, null, new WizardProblem(WizardProblemKind.Ranking, 2)));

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
    public async Task Any_other_JSON_file_and_one_that_cannot_be_asked_about_show_as_code_without_a_reason()
    {
        UseLanguage("en");
        IRenderedComponent<AttachmentViewer> viewer = await OpenAsync(new WizardFileView(null, null, null));
        Assert.Empty(viewer.FindAll("#viewer-notice"));
        Assert.Single(viewer.FindAll("#viewer-text [data-line]"));

        Server.Fault<IWizardRoundService, WizardFileView>(service => service.GetFileAsync(0, default), new HttpRequestException("Offline"));
        await viewer.InvokeAsync(() => _browser.Actions.Close());
        await viewer.InvokeAsync(() => _browser.Actions.Open(ROUND_FILE));
        viewer.WaitForAssertion(() => Assert.Single(viewer.FindAll("#viewer-text [data-line]")));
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
    [InlineData("en", "3 questions", "Answer", "Continue", "Change answers", "Finished")]
    [InlineData("ar", "3 أسئلة", "الإجابة", "متابعة", "تعديل الإجابات", "انتهى")]
    public void The_task_shows_everyone_who_began_and_a_button_to_answer(string code, string questions, string answer, string goOn, string change, string finished)
    {
        UseLanguage(code);
        WizardProgress huda = new(HUDA) { Answered = 2, FinishedAt = DefaultServerAnswers.POSTED, FileId = 2 };
        IRenderedComponent<TaskPane> pane = ShowTask(huda);

        IElement card = pane.Find("#wizard-round-1");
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

        void KeepOpened(object? sender, long id) => opened.Add(id);
    }

    private static string TextOf<TComponent>(IRenderedComponent<TComponent> screen, string selector) where TComponent : Microsoft.AspNetCore.Components.IComponent => screen.Find(selector).TextContent.Trim();

    /// <summary>The reader's own progress, finished at <paramref name="finishedAt" /> or not yet.</summary>
    private static WizardProgress Mine(DateTimeOffset? finishedAt) => new(HUDA) { IsMine = true, FinishedAt = finishedAt, FileId = finishedAt is null ? null : 2 };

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

    private IRenderedComponent<TaskPane> ShowTask(params WizardProgress[] people)
    {
        AttachmentView file = new(ROUND_FILE, "checkout.json", null, 2048, false, HUDA, DefaultServerAnswers.POSTED);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Attachments = [file] });
        Server.Answer<IWizardRoundService, IReadOnlyList<WizardRoundSummary>>(service => service.GetRoundsAsync(0, default), [new WizardRoundSummary(ROUND_FILE, "Checkout") { Total = 3, People = people }]);
        return WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK)));
    }
}
