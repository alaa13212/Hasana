using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Branding;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Calendar;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The page someone without an account fills in a Public form on.</summary>
public sealed class PublicFormScreenTests : LocalisedContextBase
{
    private static readonly Guid KEY = new("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01");

    private static readonly PublicFormView BANNER_FORM = new(new OpenFormView(71, KEY, 1, "طلب لافتة", "<p>Hello</p>",
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.Date, FormAnswerPlace.RequestedDate, "When do you need it?", string.Empty, IsRequired: false),
        new FormQuestionView(3, FormQuestionKind.LongText, FormAnswerPlace.Unlinked, "Anything else?", string.Empty, IsRequired: false),
        new FormQuestionView(4, FormQuestionKind.Files, FormAnswerPlace.Attachments, "Any pictures?", string.Empty, IsRequired: false),
    ]), ContactAsk.Required, ContactAsk.Optional, new CalendarSettings([DayOfWeek.Sunday, DayOfWeek.Monday], "Asia/Riyadh"));

    private static readonly SumAnswer SUM = new("seal", 321);

    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserStorage _storage = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubBrowserFiles _files = new();
    private readonly StubBrowserRobotCheck _robotCheck = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public PublicFormScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<IBrowserRobotCheck>(_robotCheck);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));
        Server.Answer<IOrganisationBrandingService, OrganisationBranding>(service => service.GetAsync(default), new OrganisationBranding { Name = "Al Noor", LogoId = 5 });
        Server.Answer<IPublicFormService, PublicFormView>(service => service.GetPublicFormAsync(Guid.Empty, default), BANNER_FORM);
        Server.Answer<IPublicFormService, SendingSum>(service => service.GetSumAsync(default), SendingSum.From("salt", SUM));
        Server.Answer<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), new PublicFormReceipt("شكرًا لك"));
    }

    [Theory]
    [InlineData("en", "Name", "Email(optional)", "Your answers are kept in this browser until you send them.")]
    [InlineData("ar", "الاسم", "البريد الإلكتروني(اختياري)", "تبقى إجاباتك محفوظة في هذا المتصفح حتى ترسلها.")]
    public void The_page_shows_the_organisation_and_the_form_with_name_and_email_first_and_nothing_of_the_workspace(string code, string name, string email, string kept)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> page = Show();

        Assert.Equal("Al Noor", page.Find(".public-form-organisation bdi").TextContent);
        Assert.Equal(BrandingRoutes.LogoPathOf(5), page.Find(".public-form-organisation img").GetAttribute("src"));
        Assert.Equal(["العربية", "English"], page.FindAll(".public-form-band option").Select(option => option.TextContent).OrderDescending(StringComparer.Ordinal));
        Assert.Equal("طلب لافتة", page.Find("h1 bdi").TextContent);
        Assert.Equal(["sender-name", "sender-email", "question-1"], page.FindAll("#fill-form input:not([tabindex='-1'])").Select(input => input.Id).Take(3));
        Assert.Equal((name, email), (Flat(page.Find("label[for=sender-name]").TextContent).Trim(), Flat(page.Find("label[for=sender-email]").TextContent).Trim()));
        Assert.Equal(kept, page.Find("#form-kept").TextContent);
        Assert.Empty(page.FindAll("a, nav, #form-sent-as"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_long_answer_has_formatting_only_and_a_question_for_files_takes_links_alone_without_a_scanner()
    {
        IRenderedComponent<MainLayout> page = Show();

        Assert.Empty(page.FindAll("#question-3-mention-open, #question-3-file-pick, input[type=file]"));
        Assert.False(Assert.Single(_textArea.Started).CanTakeFiles);
        Assert.Contains("Up to \u206820\u2069 links", page.Find("#question-4 legend").TextContent);
        page.Find("#question-4-attach-link-url").Change("https://example.com/board");
        page.Find("form:has(#question-4-attach-link-url)").Submit();
        page.WaitForAssertion(() => Assert.Contains("https://example.com/board", page.Find("#question-4-files").TextContent));
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.Equal("https://example.com/board", Assert.Single(Assert.Single(Sent()).Answers.Answers.Single(answer => answer.QuestionId == 4).Files!).Url));
    }

    [Theory]
    [InlineData("en", "Enter", "Enter one email address")]
    [InlineData("ar", "أدخل", "أدخل عنوان بريد إلكتروني")]
    public void Send_marks_a_missing_name_and_a_wrong_email_and_goes_to_the_first(string code, string nameless, string wrong)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#question-1").Change("A banner");
        page.Find("#sender-email").Change("nada");

        page.Find("#fill-form").Submit();

        Assert.StartsWith(nameless, page.Find("#sender-name-refusal").TextContent);
        Assert.StartsWith(wrong, page.Find("#sender-email-refusal").TextContent);
        Assert.Equal(["sender-name"], _elements.Focused);
        Assert.Empty(Sent());
        page.Find("#sender-name").Change("Nada");
        page.Find("#sender-email").Change(string.Empty);
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.Equal(new SentContact("Nada", string.Empty), Assert.Single(Sent()).Contact));
    }

    [Theory]
    [InlineData("en", "Sent", "Send another")]
    [InlineData("ar", "أُرسل", "إرسال آخر")]
    public void After_sending_only_the_forms_text_and_Send_another_show_and_nothing_stays_in_the_browser(string code, string done, string another)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
        Assert.Single(_storage.Values);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(done, page.Find("#form-sent h2").TextContent.Trim()));
        Assert.Equal("شكرًا لك", page.Find("#form-sent [dir=auto]").TextContent);
        Assert.Equal([another], page.FindAll("main button, main a").Select(button => button.TextContent.Trim()));
        Assert.Contains("form-sent", _elements.Focused);
        Assert.Empty(_storage.Values);
        page.Find("#send-another").Click();
        page.WaitForAssertion(() => Assert.True(string.IsNullOrEmpty(page.Find("#sender-name").GetAttribute("value"))));
    }

    [Fact]
    public async Task Half_filled_answers_are_there_again_when_the_form_is_opened_later_in_the_same_browser()
    {
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#sender-name").Change("Nada");
        page.Find("#sender-email").Change("nada@client.example");
        page.Find("#question-1").Change("A banner");
        page.Find("#question-3").Input("**Red**");
        page.Find("#question-2").Click();
        page.Find("[data-date='2026-12-09']").Click();

        await DisposeComponentsAsync();
        IRenderedComponent<MainLayout> later = Show();

        Assert.Equal(("Nada", "nada@client.example", "A banner", "**Red**"),
            (later.Find("#sender-name").GetAttribute("value"), later.Find("#sender-email").GetAttribute("value"), later.Find("#question-1").GetAttribute("value"), later.Find("#question-3").GetAttribute("value")));
        later.Find("#fill-form").Submit();
        later.WaitForAssertion(() => Assert.Equal(new DateOnly(2026, 12, 9), Assert.Single(Sent()).Answers.Answers.Single(answer => answer.QuestionId == 2).Date));
    }

    [Fact]
    public async Task The_sum_is_worked_out_as_the_form_is_sent_and_the_hidden_question_goes_with_it_and_is_not_kept()
    {
        IRenderedComponent<MainLayout> page = Show();
        IElement hidden = page.Find("#" + HiddenQuestion.ID);
        Assert.Equal(("-1", "off", "true", "sr-only"),
            (hidden.GetAttribute("tabindex"), hidden.GetAttribute("autocomplete"), hidden.ParentElement!.GetAttribute("aria-hidden"), hidden.ParentElement.ClassName));
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
        hidden.Change("Cheap watches");
        Assert.DoesNotContain("Cheap watches", Assert.Single(_storage.Values.Values));

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal((SUM, "Cheap watches"), (Assert.Single(Sent()).Sum, Assert.Single(Sent()).HiddenAnswer)));
        await DisposeComponentsAsync();
    }

    [Fact]
    public void Text_an_extension_put_in_the_hidden_question_is_gone_when_the_form_is_sent_again()
    {
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
        page.Find("#" + HiddenQuestion.ID).Change("Al Noor");
        Server.Refuse<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), Refusal.SendingNotChecked);
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.Contains("Send it again.", page.Find("#fill-form").TextContent));
        Assert.True(string.IsNullOrEmpty(page.Find("#" + HiddenQuestion.ID).GetAttribute("value")));
        Server.Answer<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), new PublicFormReceipt("Thanks"));

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(["Al Noor", string.Empty], Sent().Select(sent => sent.HiddenAnswer)));
        page.WaitForAssertion(() => page.Find("#form-sent"));
    }

    [Theory]
    [InlineData("en", Refusal.SendingNotChecked, "Hasana could not check that a person is sending this. Send it again.")]
    [InlineData("ar", Refusal.SendingNotChecked, "تعذّر على Hasana التحقق من أن شخصًا يرسل هذا. أرسله من جديد.")]
    [InlineData("en", Refusal.TooManyFromConnection, "Too many requests came from your internet connection. Try again later.")]
    [InlineData("ar", Refusal.TooManyFromConnection, "وصلت طلبات كثيرة من اتصالك بالإنترنت. حاول مرة أخرى لاحقًا.")]
    [InlineData("en", Refusal.FormFullToday, "This form takes no more requests today. Try again tomorrow.")]
    [InlineData("ar", Refusal.FormFullToday, "لا يستقبل هذا النموذج مزيدًا من الطلبات اليوم. حاول مرة أخرى غدًا.")]
    [InlineData("en", Refusal.FormClosed, "This form is closed and takes no answers now.")]
    [InlineData("ar", Refusal.FormClosed, "هذا النموذج مغلق ولا يستقبل إجابات الآن.")]
    public void A_sending_that_is_stopped_says_why_and_keeps_the_answers(string code, Refusal reason, string told)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
        Server.Refuse<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), reason);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(told, page.Find("#fill-form").TextContent));
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
        Assert.Single(_storage.Values);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This form takes no more requests today. Try again tomorrow.")]
    [InlineData("ar", "لا يستقبل هذا النموذج مزيدًا من الطلبات اليوم. حاول مرة أخرى غدًا.")]
    public void A_form_that_takes_no_more_today_says_so_before_anything_is_filled_in(string code, string told)
    {
        UseLanguage(code);
        Server.Refuse<IPublicFormService, PublicFormView>(service => service.GetPublicFormAsync(Guid.Empty, default), Refusal.FormFullToday);

        IRenderedComponent<MainLayout> page = Show();

        Assert.Equal(told, page.Find("main").TextContent.Trim());
        Assert.Empty(page.FindAll("form"));
    }

    [Fact]
    public async Task What_cannot_be_read_from_the_browser_starts_the_form_empty()
    {
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#sender-name").Change("Nada");
        _storage.Values[Assert.Single(_storage.Values.Keys)] = "not json";
        await DisposeComponentsAsync();

        Assert.True(string.IsNullOrEmpty(Show().Find("#sender-name").GetAttribute("value")));
    }

    [Theory]
    [InlineData("en", "This form was changed while you were filling it in.")]
    [InlineData("ar", "تغيّر هذا النموذج أثناء تعبئته")]
    public void A_form_changed_meanwhile_keeps_the_name_and_the_answers(string code, string told)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
        Server.Answer<IPublicFormService, PublicFormView>(service => service.GetPublicFormAsync(Guid.Empty, default),
            BANNER_FORM with { Form = BANNER_FORM.Form with { Version = 2, Questions = [BANNER_FORM.Form.Questions[0]] } });
        Server.Refuse<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), Refusal.FormChanged);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.StartsWith(told, page.Find("#form-changed").TextContent));
        Assert.Contains("form-changed", _elements.Focused);
        Assert.Equal(("Nada", "A banner"), (page.Find("#sender-name").GetAttribute("value"), page.Find("#question-1").GetAttribute("value")));
        Assert.Empty(page.FindAll("#question-3-field"));
    }

    [Theory]
    [InlineData("en", "This form is closed and takes no answers now.", "forms/5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01")]
    [InlineData("ar", "هذا النموذج مغلق ولا يستقبل إجابات الآن.", "forms/5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01")]
    [InlineData("en", "This form is closed and takes no answers now.", "forms/71")]
    public void A_closed_form_and_an_address_that_is_no_link_show_one_line(string code, string closed, string path)
    {
        UseLanguage(code);
        Server.Refuse<IPublicFormService, PublicFormView>(service => service.GetPublicFormAsync(Guid.Empty, default), Refusal.FormClosed);

        IRenderedComponent<MainLayout> page = Show(path);

        Assert.Equal(closed, page.Find("main").TextContent.Trim());
        Assert.Empty(page.FindAll("form, a"));
    }

    [Fact]
    public void A_form_for_the_organisation_alone_goes_to_the_sign_in_page()
    {
        Server.Refuse<IPublicFormService, PublicFormView>(service => service.GetPublicFormAsync(Guid.Empty, default), Refusal.FormNeedsSignIn);

        Show();

        Assert.Contains("/sign-in?return-to=%2Fforms%2F", Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Up to 10 files in the whole form, 25 MB each at most, and links", "Your answers are kept in this browser until you send them, except the files.")]
    [InlineData("ar", "بحد أقصى 10 من الملفات في النموذج كله، ولا يتجاوز حجم كل منها 25 MB، إضافة إلى الروابط", "تبقى إجاباتك محفوظة في هذا المتصفح حتى ترسلها، ما عدا الملفات.")]
    public void With_a_scanner_files_go_with_the_form_and_are_not_kept_in_the_browser(string code, string limits, string kept)
    {
        UseLanguage(code);
        AnswerForm(BANNER_FORM with { FileSizeLimit = OutsideSending.MAX_FILE_BYTES });
        _files.Answer.Add(new SentFile("hero.png", 5) { Seal = "sealed" });
        IRenderedComponent<MainLayout> page = Show();
        Assert.Contains(limits, Flat(page.Find("#question-4 legend").TextContent));
        Assert.Equal(kept, page.Find("#form-kept").TextContent);

        page.Find("#question-4-attach-file").Change("hero.png");
        page.WaitForAssertion(() => Assert.Contains("hero.png", page.Find("#question-4-files").TextContent));
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");

        Assert.Equal(new FileDestination(PublicFormRoutes.UploadPathOf(KEY), OutsideSending.MAX_FILE_BYTES), Assert.Single(_files.Sent));
        Assert.DoesNotContain("hero.png", Assert.Single(_storage.Values.Values));
        Assert.Empty(page.FindAll("#question-4-files a"));
        AssertFitsAPhone(page);
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.Equal(new AnswerFile("hero.png", Seal: "sealed"), Assert.Single(Assert.Single(Sent()).Answers.Answers.Single(answer => answer.QuestionId == 4).Files!)));
    }

    [Theory]
    [InlineData("en", "Add at most 10 files in the whole form. For more, add links.")]
    [InlineData("ar", "لا يزيد عدد الملفات في النموذج كله على 10. لإضافة المزيد استخدم الروابط.")]
    public void An_11th_file_is_marked_before_the_form_is_sent(string code, string told)
    {
        UseLanguage(code);
        AnswerForm(BANNER_FORM with { FileSizeLimit = OutsideSending.MAX_FILE_BYTES });
        _files.Answer.AddRange(Enumerable.Range(0, OutsideSending.MAX_FILES + 1).Select(number => new SentFile($"{number}.png", 5) { Seal = $"sealed {number}" }));
        IRenderedComponent<MainLayout> page = Show();
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
        page.Find("#question-4-attach-file").Change("many");
        page.WaitForAssertion(() => page.Find("#question-4-files"));

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(told, page.Find("#question-4-refusal").TextContent.Trim()));
        Assert.Empty(Sent());
    }

    [Fact]
    public void Without_keys_no_check_is_started()
    {
        IRenderedComponent<MainLayout> page = Show();

        Assert.Empty(page.FindAll("#robot-check"));
        Assert.Empty(_robotCheck.Started);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void With_keys_the_check_shows_in_the_pages_language_and_what_it_gave_goes_with_the_form(string code)
    {
        UseLanguage(code);
        AnswerForm(BANNER_FORM with { TurnstileSiteKey = "site" });
        IRenderedComponent<MainLayout> page = Show();
        Assert.Equal(new RobotCheckPlace("robot-check", "site", code), Assert.Single(_robotCheck.Started));

        Fill(page);
        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => page.Find("#form-sent"));
        Assert.Equal("a-pass", Assert.Single(Sent()).RobotCheck);
    }

    [Theory]
    [InlineData("en", true, "Complete the check that you are not a robot, then send again.")]
    [InlineData("ar", true, "أكمل التحقق من أنك لست روبوتًا، ثم أرسل من جديد.")]
    [InlineData("en", false, "The check that you are not a robot is out of reach, so this form cannot be sent right now.")]
    [InlineData("ar", false, "تعذّر الوصول إلى التحقق من أنك لست روبوتًا، لذا لا يمكن إرسال هذا النموذج الآن.")]
    public void Without_a_passed_check_nothing_is_sent_and_the_page_says_why_and_keeps_the_answers(string code, bool isReached, string told)
    {
        UseLanguage(code);
        AnswerForm(BANNER_FORM with { TurnstileSiteKey = "site" });
        _robotCheck.Answer = new RobotCheckAnswer(null, isReached);
        IRenderedComponent<MainLayout> page = Show();
        Fill(page);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(told, page.Find("#fill-form").TextContent));
        Assert.Empty(Sent());
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
        Assert.Single(_storage.Values);
        _robotCheck.Answer = new RobotCheckAnswer("a-pass", IsReached: true);
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => page.Find("#form-sent"));
    }

    [Fact]
    public void Each_sending_that_is_refused_has_the_visitor_checked_again()
    {
        AnswerForm(BANNER_FORM with { TurnstileSiteKey = "site" });
        IRenderedComponent<MainLayout> page = Show();
        Fill(page);
        Server.Refuse<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), Refusal.RobotCheckUnreachable);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Contains("out of reach", page.Find("#fill-form").TextContent));
        Assert.Equal(1, _robotCheck.Renewals);
    }

    [Fact]
    public void Keys_entered_while_the_form_was_filled_in_bring_their_check_once_it_is_sent()
    {
        IRenderedComponent<MainLayout> page = Show();
        Fill(page);
        AnswerForm(BANNER_FORM with { TurnstileSiteKey = "new" });
        Server.Refuse<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), Refusal.RobotCheckNotPassed);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal("new", Assert.Single(_robotCheck.Started).SiteKey));
        Assert.Contains("Complete the check", page.Find("#fill-form").TextContent);
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(true, "new")]
    [InlineData(false, null)]
    [InlineData(false, "new")]
    public void Keys_removed_or_replaced_while_the_page_is_open_are_followed_once_the_check_is_out_of_reach(bool isInBrowser, string? siteKeyOfNow)
    {
        PublicFormView form = BANNER_FORM with { TurnstileSiteKey = "old", FileSizeLimit = OutsideSending.MAX_FILE_BYTES };
        AnswerForm(form);
        _files.Answer.Add(new SentFile("hero.png", 5) { Seal = "sealed" });
        IRenderedComponent<MainLayout> page = Show();
        Fill(page);
        page.Find("#question-4-attach-file").Change("hero.png");
        page.WaitForAssertion(() => page.Find("#question-4-files"));
        AnswerForm(form with { TurnstileSiteKey = siteKeyOfNow });
        if (isInBrowser)
            _robotCheck.Answer = new RobotCheckAnswer(null, IsReached: false);
        else
            Server.Refuse<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), Refusal.RobotCheckUnreachable);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Contains("out of reach", page.Find("#fill-form").TextContent));
        Assert.Equal(siteKeyOfNow is null ? ["old"] : ["old", "new"], _robotCheck.Started.Select(place => place.SiteKey));
        Assert.Equal(siteKeyOfNow is null ? 0 : 1, page.FindAll("#robot-check").Count);
        _robotCheck.Answer = new RobotCheckAnswer("a-pass", IsReached: true);
        Server.Answer<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), new PublicFormReceipt("Thanks"));
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => page.Find("#form-sent"));
        PublicFormSubmission sent = Sent()[^1];
        Assert.Equal(siteKeyOfNow is null ? null : "a-pass", sent.RobotCheck);
        Assert.Equal("hero.png", Assert.Single(sent.Answers.Answers.Single(answer => answer.QuestionId == 4).Files!).Name);
    }

    [Theory]
    [InlineData(true, "out of reach")]
    [InlineData(false, "Complete the check")]
    public void A_form_that_cannot_be_read_again_leaves_the_refusal_of_the_sending(bool isInBrowser, string told)
    {
        AnswerForm(BANNER_FORM with { TurnstileSiteKey = "site" });
        IRenderedComponent<MainLayout> page = Show();
        Fill(page);
        Server.Refuse<IPublicFormService, PublicFormView>(service => service.GetPublicFormAsync(Guid.Empty, default), Refusal.FormFullToday);
        if (isInBrowser)
            _robotCheck.Answer = new RobotCheckAnswer(null, IsReached: false);
        else
            Server.Refuse<IPublicFormService, PublicFormReceipt>(service => service.SendPublicFormAsync(default!, default), Refusal.RobotCheckNotPassed);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(told, page.Find("#fill-form").TextContent));
        Assert.Single(page.FindAll("#robot-check"));
    }

    [Fact]
    public void Keys_replaced_meanwhile_are_taken_with_a_missing_answer_on_a_form_that_did_not_change()
    {
        AnswerForm(BANNER_FORM with { TurnstileSiteKey = "old" });
        IRenderedComponent<MainLayout> page = Show();
        AnswerForm(BANNER_FORM with { TurnstileSiteKey = "new" });

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(["old", "new"], _robotCheck.Started.Select(place => place.SiteKey)));
        Assert.Empty(page.FindAll("#form-changed"));
    }

    [Theory]
    [InlineData("en", "Question 1 of 6", "Question 2 of 6", "Question 3 of 6", "Check your answers")]
    [InlineData("ar", "السؤال 1 من 6", "السؤال 2 من 6", "السؤال 3 من 6", "راجع إجاباتك")]
    public void A_form_asked_one_question_at_a_time_starts_with_the_name_and_the_email(string code, string first, string second, string third, string check)
    {
        UseLanguage(code);
        AnswerForm(BANNER_FORM with { Form = BANNER_FORM.Form with { Pace = FormPace.OneQuestionAtATime } });
        IRenderedComponent<MainLayout> page = Show();
        Assert.Equal((first, "sender-name"), (Step(page), ShownField(page)));

        page.Find("#fill-form").Submit();
        Assert.NotEmpty(page.FindAll("#sender-name-refusal"));
        Assert.Equal("sender-name", ShownField(page));
        page.Find("#sender-name").Change("Nada");
        page.Find("#fill-form").Submit();
        Assert.Equal((second, "sender-email"), (Step(page), ShownField(page)));
        AssertFitsAPhone(page);
        page.Find("#fill-form").Submit();
        Assert.Equal((third, "question-1"), (Step(page), ShownField(page)));
        page.Find("#question-1").Change("A banner");
        for (int question = 0; question < 4; question++)
            page.Find("#fill-form").Submit();

        Assert.Equal(check, page.Find("#check-answers h2").TextContent);
        Assert.Empty(Sent());
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.Equal(new SentContact("Nada", string.Empty), Assert.Single(Sent()).Contact));
    }

    /// <summary>The id of the one field of the first three that shows.</summary>
    private static string? ShownField(IRenderedComponent<MainLayout> page) =>
        Assert.Single(page.FindAll("#sender-name, #sender-email, #question-1"), field => field.Closest("[hidden]") is null).Id;

    private static void Fill(IRenderedComponent<MainLayout> page)
    {
        page.Find("#sender-name").Change("Nada");
        page.Find("#question-1").Change("A banner");
    }

    private void AnswerForm(PublicFormView form) => Server.Answer<IPublicFormService, PublicFormView>(service => service.GetPublicFormAsync(Guid.Empty, default), form);

    private IReadOnlyList<PublicFormSubmission> Sent() => Server.Sent<IPublicFormService, PublicFormSubmission>(service => service.SendPublicFormAsync(default!, default));

    private IRenderedComponent<MainLayout> Show(string? path = null)
    {
        Navigation.NavigateTo(path ?? $"forms/{KEY}");
        return Render<MainLayout>();
    }
}
