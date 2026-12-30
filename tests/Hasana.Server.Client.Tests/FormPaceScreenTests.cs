using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Drafts;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>A Form filled in one question at a time, and the draft the page keeps of any Form.</summary>
public sealed class FormPaceScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;
    private const int WEB = 11;
    private const int PRINT = 12;

    private static readonly TimeSpan PAUSE = TimeSpan.FromSeconds(2);
    private static readonly Guid KEY = new("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01");
    private static readonly SignedInPerson OMAR = new(9, "Omar Haddad", false, HasLetterShortcuts: true);

    private static readonly OpenFormView ONE_PAGE = new(BANNER, KEY, 1, "طلب لافتة", "<p>Hello</p>",
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.Heading, FormAnswerPlace.Unlinked, "المقاسات", string.Empty, IsRequired: false),
        new FormQuestionView(3, FormQuestionKind.SingleChoice, FormAnswerPlace.Unlinked, "Where?", string.Empty, IsRequired: false) { Options = [new FormOptionView(WEB, "Web"), new FormOptionView(PRINT, "Print")] },
        new FormQuestionView(4, FormQuestionKind.Number, FormAnswerPlace.Unlinked, "How many copies?", string.Empty, IsRequired: true) { ShownFor = [PRINT] },
    ]);

    private static readonly OpenFormView PACED = ONE_PAGE with { Pace = FormPace.OneQuestionAtATime };

    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _changes = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    private IReadOnlyList<SaveFormDraftForm> Saves => Server.Sent<IFormDraftService, SaveFormDraftForm>(service => service.SaveFormDraftAsync(default!, default));

    private IReadOnlyList<FormSubmission> Sent => Server.Sent<IFormService, FormSubmission>(service => service.SendAsync(default!, default));

    public FormPaceScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), PACED);
        Server.Answer<IFormService, SentForm>(service => service.SendAsync(default!, default), new SentForm(44, "Thanks"));
    }

    [Theory]
    [InlineData("en", "Question 1 of 2", "Question 2 of 3", "Next", "Back", "Check your answers", "Send")]
    [InlineData("ar", "السؤال 1 من 2", "السؤال 2 من 3", "التالي", "السابق", "راجع إجاباتك", "إرسال")]
    public void One_question_shows_at_a_time_and_the_last_page_has_every_answer_to_change(string code, string first, string second, string next, string back, string check, string send)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        Assert.Equal((first, next), (Step(page), Submit(page).TextContent.Trim()));
        Assert.Equal(["question-1"], Shown(page));
        Assert.Empty(page.FindAll("#form-back"));
        Assert.NotEmpty(page.FindAll("#introduction"));

        page.Find("#question-1").Change("A banner");
        GoOn(page);
        Assert.Equal(["question-3"], Shown(page));
        Assert.Contains("المقاسات", page.FindAll(".form-question:not([hidden])").Select(question => question.TextContent.Trim()));
        Assert.Empty(page.FindAll("#introduction"));
        page.Find($"#question-3-{PRINT}").Change(true);
        Assert.Equal((second, back), (Step(page), page.Find("#form-back").TextContent.Trim()));
        AssertFitsAPhone(page);

        GoOn(page);
        page.Find("#question-4").Change("20");
        GoOn(page);
        Assert.Equal((check, send), (page.Find("#check-answers h2").TextContent, Submit(page).TextContent.Trim()));
        Assert.Equal(["question-1", "question-3", "question-4"], Shown(page));
        Assert.Equal(["question-3", "question-4", "check-answers"], _elements.Focused);
        Assert.Empty(Sent);
        page.Find("#question-1").Change("A poster");
        GoOn(page);
        page.WaitForAssertion(() => Assert.Equal("A poster", Assert.Single(Sent).Answers[0].Text));
    }

    [Theory]
    [InlineData("en", "This one needs an answer.")]
    [InlineData("ar", "هذا السؤال يحتاج إلى إجابة.")]
    public void Next_checks_the_question_shown_alone(string code, string missing)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();

        GoOn(page);

        Assert.Equal(missing, page.Find("#question-1-refusal").TextContent);
        Assert.Equal(["question-1"], Shown(page));
        page.Find("#question-1").Change("A banner");
        GoOn(page);
        page.Find($"#question-3-{PRINT}").Change(true);
        GoOn(page);
        Assert.Equal(["question-4"], Shown(page));
        Assert.Empty(page.FindAll("#question-4-refusal"));
    }

    [Fact]
    public void Back_returns_to_the_answer_before_and_from_the_last_page_too()
    {
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        GoOn(page);
        GoOn(page);
        Assert.NotEmpty(page.FindAll("#check-answers"));

        page.Find("#form-back").Click();
        Assert.Equal(["question-3"], Shown(page));
        page.Find("#form-back").Click();

        Assert.Equal(["question-1"], Shown(page));
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Draft saved. Only you can see it, and you can find it on Home.")]
    [InlineData("ar", "حُفظت المسودة، ولا يراها غيرك، وتجدها في الرئيسية.")]
    public void Answers_are_kept_as_given_and_no_longer_once_they_are_sent(string code, string kept)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show(ONE_PAGE);
        Assert.Empty(page.FindAll("#form-draft"));

        page.Find("#question-1").Change("A banner");
        _clock.Advance(PAUSE);

        page.WaitForAssertion(() => Assert.Equal((KEY, 0L, "A banner"), (Assert.Single(Saves).Key, Saves[0].BaseVersion, Assert.Single(Saves[0].Answers).Text)));
        page.WaitForAssertion(() => Assert.Contains(kept, page.Find("#form-draft").TextContent));
        AssertFitsAPhone(page);
        GoOn(page);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#form-sent")));
        _clock.Advance(PAUSE);
        Assert.Single(Saves);
    }

    [Fact]
    public void A_draft_comes_back_after_its_last_answer()
    {
        Keep("A banner");

        IRenderedComponent<FormPage> page = Show();

        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
        Assert.Equal(["question-3"], Shown(page));
        Assert.NotEmpty(page.FindAll("#form-draft-discard"));
    }

    [Fact]
    public void A_discarded_draft_leaves_the_form_empty()
    {
        Keep("A banner");
        IRenderedComponent<FormPage> page = Show(ONE_PAGE);

        page.Find("#form-draft-discard-dialog .btn-error, #form-draft-discard-confirm").Click();

        page.WaitForAssertion(() => Assert.True(string.IsNullOrEmpty(page.Find("#question-1").GetAttribute("value"))));
        Assert.Equal([BANNER], Server.Sent<IFormDraftService, long>(service => service.DiscardFormDraftAsync(0, default)));
        Assert.Empty(page.FindAll("#form-draft"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_form_that_asks_for_files_is_emptied_with_its_draft(bool isElsewhere)
    {
        Keep("A banner");
        IRenderedComponent<FormPage> page = Show(ONE_PAGE with { Questions = [.. ONE_PAGE.Questions, new FormQuestionView(5, FormQuestionKind.Files, FormAnswerPlace.Attachments, "Any pictures?", string.Empty, IsRequired: false)] });

        await EmptyAsync(page, isElsewhere);

        page.WaitForAssertion(() => Assert.True(string.IsNullOrEmpty(page.Find("#question-1").GetAttribute("value"))));
        Assert.NotEmpty(page.FindAll("#question-5-attach-link-url"));
    }

    [Theory]
    [InlineData(false, "Question 1 of 2")]
    [InlineData(true, "Question 1 of 2")]
    public async Task A_paced_form_starts_over_once_its_draft_is_discarded_or_gone_elsewhere(bool isElsewhere, string first)
    {
        SubmittedAnswer[] all = [new() { QuestionId = 1, Text = "A banner" }, new() { QuestionId = 3, OptionIds = [PRINT] }, new() { QuestionId = 4, Number = 20 }];
        Keep(1, all);
        IRenderedComponent<FormPage> page = Show();
        Assert.NotEmpty(page.FindAll("#check-answers"));

        await EmptyAsync(page, isElsewhere);
        page.WaitForAssertion(() => Assert.Equal(first, Step(page)));
        Assert.Equal(["question-1"], Shown(page));

        Keep(2, all[..2]);
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));
        GoOn(page);
        GoOn(page);
        Assert.Equal(["question-4"], Shown(page));
        await EmptyAsync(page, isElsewhere);
        page.WaitForAssertion(() => Assert.Equal(first, Step(page)));
        Assert.Equal(["question-1"], Shown(page));
    }

    [Fact]
    public async Task Fewer_questions_after_another_devices_answer_never_leave_a_number_above_their_count()
    {
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        GoOn(page);
        page.Find($"#question-3-{PRINT}").Change(true);
        GoOn(page);
        Assert.Equal("Question 3 of 3", Step(page));
        _clock.Advance(PAUSE);
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#form-draft")));

        Keep(2, new SubmittedAnswer { QuestionId = 1, Text = "A banner" }, new SubmittedAnswer { QuestionId = 3, OptionIds = [WEB] });
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));

        page.WaitForAssertion(() => Assert.Equal("Question 2 of 2", Step(page)));
        Assert.Equal(["question-3"], Shown(page));
    }

    [Fact]
    public void A_form_changed_meanwhile_takes_the_drafts_answers_to_its_new_questions()
    {
        IRenderedComponent<FormPage> page = Show(ONE_PAGE);
        page.Find("#question-1").Change("A banner");
        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default),
            ONE_PAGE with { Version = 2, Questions = [.. ONE_PAGE.Questions, new FormQuestionView(5, FormQuestionKind.ShortText, FormAnswerPlace.Unlinked, "Which paper?", string.Empty, IsRequired: false)] });
        Keep(2, new SubmittedAnswer { QuestionId = 1, Text = "Older" }, new SubmittedAnswer { QuestionId = 5, Text = "Matt" });
        Server.Refuse<IFormService, SentForm>(service => service.SendAsync(default!, default), Refusal.FormChanged);

        GoOn(page);

        page.WaitForAssertion(() => Assert.Equal("Matt", page.Find("#question-5").GetAttribute("value")));
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
    }

    [Fact]
    public async Task What_another_device_answered_shows_unless_something_is_being_answered_here()
    {
        IRenderedComponent<FormPage> page = Show(ONE_PAGE);

        Keep("From the phone");
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));
        Assert.Equal("From the phone", page.Find("#question-1").GetAttribute("value"));
        page.Find("#question-1").Change("Typed here");
        Keep("From the phone again", 2);
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));

        Assert.Equal("Typed here", page.Find("#question-1").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "This form is closed and takes no answers now.", "Your answers are kept as a draft.")]
    [InlineData("ar", "هذا النموذج مغلق ولا يستقبل إجابات الآن.", "إجاباتك محفوظة كمسودة")]
    public void A_closed_form_says_that_the_draft_waits(string code, string closed, string waits)
    {
        UseLanguage(code);
        Keep("A banner");
        Server.Refuse<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), Refusal.FormClosed);

        IRenderedComponent<FormPage> page = Render();

        Assert.Equal("Banner request", page.Find("h1").TextContent.Trim());
        Assert.Equal(closed, page.Find("#draft-waits p").TextContent);
        Assert.StartsWith(waits, page.Find("#draft-waits p + p").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll(".alert-error"));
        Assert.Empty(page.FindAll("#fill-form"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This form is closed and takes no answers now.")]
    [InlineData("ar", "هذا النموذج مغلق ولا يستقبل إجابات الآن.")]
    public async Task A_form_deleted_while_it_is_filled_in_keeps_the_answers_on_the_page_and_says_that_it_is_closed(string code, string closed)
    {
        UseLanguage(code);
        Keep("A banner");
        IRenderedComponent<FormPage> page = Show(ONE_PAGE);
        Server.Refuse<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), Refusal.FormClosed);

        await EmptyAsync(page, isElsewhere: true);

        page.WaitForAssertion(() => Assert.Equal(closed, page.Find("#form-closed p").TextContent));
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
        Assert.Empty(page.FindAll("#form-draft"));
        _clock.Advance(PAUSE);
        Assert.Empty(Saves);
        AssertFitsAPhone(page);

        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), ONE_PAGE);
        Keep("A banner", 2);
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));
        Assert.Empty(page.FindAll("#form-closed"));
    }

    [Fact]
    public async Task What_was_typed_since_the_last_save_stays_too_when_the_form_is_deleted()
    {
        Keep("A banner");
        IRenderedComponent<FormPage> page = Show(ONE_PAGE);
        page.Find("#question-1").Change("A banner for spring");
        Server.Refuse<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), Refusal.FormClosed);

        await EmptyAsync(page, isElsewhere: true);

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#form-closed")));
        Assert.Equal("A banner for spring", page.Find("#question-1").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Your saved draft could not be loaded")]
    [InlineData("ar", "تعذّر تحميل مسودتك المحفوظة")]
    public void A_draft_that_could_not_be_read_is_told_and_nothing_is_kept(string code, string told)
    {
        UseLanguage(code);
        Server.Fault<IFormDraftService, FoundFormDraft>(service => service.GetFormDraftAsync(Guid.Empty, default), new HttpRequestException());
        IRenderedComponent<FormPage> page = Show(ONE_PAGE);

        page.Find("#question-1").Change("A banner");
        _clock.Advance(PAUSE);

        Assert.StartsWith(told, page.Find("#form-draft-unread").TextContent, StringComparison.Ordinal);
        Assert.Empty(Saves);
    }

    private static void GoOn(IRenderedComponent<FormPage> page) => page.Find("#fill-form").Submit();

    private static IElement Submit(IRenderedComponent<FormPage> page) => page.Find("#fill-form .form-submit");

    /// <summary>The ids of the fields that show.</summary>
    private static List<string?> Shown(IRenderedComponent<FormPage> page) =>
        page.FindAll("#question-1, #question-3, #question-4").Where(field => field.Closest("[hidden]") is null).Select(field => field.Id).ToList();

    /// <summary>Has the server hold a draft that answers the first question.</summary>
    private void Keep(string answer, long version = 1) => Keep(version, new SubmittedAnswer { QuestionId = 1, Text = answer });

    /// <summary>Has the server hold a draft with <paramref name="answers" />.</summary>
    private void Keep(long version, params SubmittedAnswer[] answers) => Server.Answer<IFormDraftService, FoundFormDraft>(service => service.GetFormDraftAsync(Guid.Empty, default),
        new FoundFormDraft(new FormDraftView(new DraftedForm(BANNER, KEY, "Banner request", IsOpen: true), version, answers)));

    /// <summary>Has the draft discarded here, or gone from another tab.</summary>
    private async Task EmptyAsync(IRenderedComponent<FormPage> page, bool isElsewhere)
    {
        Server.Answer<IFormDraftService, FoundFormDraft>(service => service.GetFormDraftAsync(Guid.Empty, default), new FoundFormDraft(null));
        if (isElsewhere)
            await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));
        else
            await page.Find("#form-draft-discard-dialog .btn-error, #form-draft-discard-confirm").ClickAsync(new());
    }

    private IRenderedComponent<FormPage> Show(OpenFormView form)
    {
        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), form);
        return Show();
    }

    private IRenderedComponent<FormPage> Show()
    {
        IRenderedComponent<FormPage> page = Render();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#fill-form")));
        return page;
    }

    private IRenderedComponent<FormPage> Render() => Render<CascadingValue<SignedInPerson>>(parameters => parameters
        .Add(value => value.Value, OMAR)
        .AddChildContent<FormPage>(form => form.Add(page => page.Key, KEY))).FindComponent<FormPage>();
}
