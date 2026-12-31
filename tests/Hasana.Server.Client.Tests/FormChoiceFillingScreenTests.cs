using Bunit;
using Hasana.Application.Attachments;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Attachments;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Answering choice, yes or no and file questions, and questions that show only for some answers.</summary>
public sealed class FormChoiceFillingScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;

    private static readonly Guid BANNER_KEY = new("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01");

    private static readonly SignedInPerson OMAR = new(9, "Omar Haddad", false, HasLetterShortcuts: true);

    private static readonly OpenFormView BANNER_FORM = new(BANNER, BANNER_KEY, 1, "Banner request", string.Empty,
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true) { Limits = new FormAnswerLimits { MaxCharacters = 60 } },
        new FormQuestionView(2, FormQuestionKind.SingleChoice, FormAnswerPlace.Unlinked, "Which channel?", string.Empty, IsRequired: false) { Options = [new FormOptionView(21, "Web"), new FormOptionView(22, "تطبيق")] },
        new FormQuestionView(3, FormQuestionKind.YesNo, FormAnswerPlace.Unlinked, "New screen?", string.Empty, IsRequired: true)
        {
            Options = [new FormOptionView(31, string.Empty, true), new FormOptionView(32, string.Empty, false)],
            ShownFor = [22],
        },
        new FormQuestionView(4, FormQuestionKind.Number, FormAnswerPlace.Unlinked, "How wide?", string.Empty, IsRequired: true)
        {
            Limits = new FormAnswerLimits { MinNumber = 1, MaxNumber = 2500, IsWholeNumber = true },
            ShownFor = [31],
        },
        new FormQuestionView(5, FormQuestionKind.MultipleChoice, FormAnswerPlace.Unlinked, "Which colours?", string.Empty, IsRequired: false) { Options = [new FormOptionView(51, "Red"), new FormOptionView(52, "Blue")] },
        new FormQuestionView(6, FormQuestionKind.Files, FormAnswerPlace.Attachments, "Any pictures?", string.Empty, IsRequired: false),
    ]);

    private readonly StubBrowserFiles _files = new();
    private readonly StubChangeFeed _changes = new();

    public FormChoiceFillingScreenTests()
    {
        Services.AddSingleton<IBrowserFiles>(_files);
        Services.AddSingleton<IChangeFeed>(_changes);
        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), BANNER_FORM);
        Server.Answer<IFormService, SentForm>(service => service.SendAsync(default!, default), new SentForm(44, string.Empty));
        Server.Answer<IAttachmentService>(service => service.RemoveAsync(0, default));
    }

    [Theory]
    [InlineData("en", "Yes, No", "Up to 60 characters", "From 1 to 2,500, Whole numbers only", "Up to 20 files and links")]
    [InlineData("ar", "نعم, لا", "بحد أقصى 60 من الأحرف", "من 1 إلى 2,500، أعداد صحيحة فقط", "بحد أقصى 20 من الملفات والروابط")]
    public void Options_and_limits_show_in_the_language_of_the_reader(string code, string yesNo, string characters, string range, string files)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-2-22").Change(true);
        page.Find("#question-3-31").Change(true);

        Assert.Equal(["Web", "تطبيق"], page.FindAll("#question-2 bdi[dir=auto]").Skip(1).Select(option => option.TextContent));
        Assert.Equal(yesNo, string.Join(", ", page.FindAll("#question-3 label").Select(option => option.TextContent.Trim())));
        Assert.Equal([characters, range, files], page.FindAll(".question-help").Select(help => Plain(help.TextContent)));
        AssertFitsAPhone(page);

        static string Plain(string text) => string.Concat(text.Where(letter => letter is not ('\u2068' or '\u2069')));
    }

    [Fact]
    public void Questions_come_and_go_with_the_answers_they_depend_on_and_hidden_answers_are_not_sent()
    {
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        Assert.Empty(page.FindAll("#question-3, #question-4"));

        page.Find("#question-2-22").Change(true);
        page.Find("#question-3-31").Change(true);
        page.Find("#question-4").Change("120");
        page.Find("#question-2-21").Change(true);
        Assert.Empty(page.FindAll("#question-3, #question-4"));
        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([1L, 2L], Assert.Single(Sent()).Answers.Select(answer => answer.QuestionId)));
    }

    [Fact]
    public void An_answer_hidden_and_shown_again_is_still_there_and_an_unreadable_one_does_not_hold_up_sending()
    {
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        page.Find("#question-2-22").Change(true);
        page.Find("#question-3-31").Change(true);
        page.Find("#question-4").Change("120");
        page.Find("#question-3-32").Change(true);
        page.Find("#question-3-31").Change(true);
        Assert.Equal("120", page.Find("#question-4").GetAttribute("value"));

        page.Find("#question-4").Change("wide");
        page.Find("#question-3-32").Change(true);
        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([1L, 2L, 3L], Assert.Single(Sent()).Answers.Select(answer => answer.QuestionId)));
    }

    [Theory]
    [InlineData("en", "This one needs an answer.", "Use a whole number.", "That number is outside the limits of this question.")]
    [InlineData("ar", "هذا السؤال يحتاج إلى إجابة.", "استخدم عددًا صحيحًا.", "هذا الرقم خارج حدود السؤال.")]
    public void Shown_answers_are_held_to_their_question_before_sending(string code, string missing, string fraction, string outside)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        page.Find("#question-2-22").Change(true);

        page.Find("#fill-form").Submit();
        Assert.Equal(missing, page.Find("#question-3-refusal").TextContent);
        page.Find("#question-3-31").Change(true);
        page.Find("#question-4").Change("2.5");
        page.Find("#fill-form").Submit();
        Assert.Equal(fraction, page.Find("#question-4-refusal").TextContent);
        page.Find("#question-4").Change("2501");
        page.Find("#fill-form").Submit();

        Assert.Equal(outside, page.Find("#question-4-refusal").TextContent);
        Assert.Empty(Sent());
    }

    [Theory]
    [InlineData("en", "Clear answer")]
    [InlineData("ar", "مسح الإجابة")]
    public void One_option_replaces_another_several_go_together_and_an_optional_pick_is_cleared(string code, string clear)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        page.Find("#question-2-21").Change(true);
        page.Find("#question-5-52").Change(true);
        page.Find("#question-5-51").Change(true);
        Assert.Equal(["radio", "checkbox"], new[] { "#question-2-21", "#question-5-51" }.Select(option => page.Find(option).GetAttribute("type")));
        Assert.Equal(clear, page.Find("#question-2-clear").TextContent.Trim());

        page.Find("#question-2-clear").Click();
        page.Find("#question-5-52").Change(false);
        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([(1L, null), (5L, "51")], Assert.Single(Sent()).Answers.Select(answer => (answer.QuestionId, answer.OptionIds is { } picked ? string.Join(' ', picked) : null))));
    }

    [Theory]
    [InlineData("en", "Scanning for malware")]
    [InlineData("ar", "جارٍ الفحص من البرامج الضارة")]
    public async Task Files_and_links_are_added_shown_with_their_scan_taken_off_and_sent(string code, string scanning)
    {
        UseLanguage(code);
        Server.Answer<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default), new Dictionary<long, ScanState> { [81] = ScanState.Scanning });
        _files.Answer.AddRange([new SentFile("hero.png", 3, 81), new SentFile("brief.pdf", 3, 82), new SentFile("big.mov", 9, Refusal: Refusal.AttachmentTooLarge)]);
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");

        page.Find("#question-6-attach-file").Change("hero.png");
        page.Find("#question-6-attach-link-url").Change("https://example.com/brief");
        page.Find("#question-6-attach-link-form").Submit();

        Assert.Equal(AttachmentRoutes.UploadPathOf(new AttachmentPlace { FormId = BANNER }), Assert.Single(_files.Sent).Address);
        Assert.Contains("big.mov", page.Find("#question-6-attach").TextContent);
        Assert.Equal(3, page.FindAll("#question-6-files > li").Count);
        Assert.Equal(scanning, page.Find("#question-6-file-81 .scan-state").TextContent);
        Server.Answer<IAttachmentService, IReadOnlyDictionary<long, ScanState>>(service => service.GetBlockedAsync(default!, default), new Dictionary<long, ScanState>());
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));
        Assert.Empty(page.FindAll(".scan-state"));
        page.Find("#drop-question-6-file-82").Click();
        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([new AnswerFile("hero.png", 81), new AnswerFile("", Url: "https://example.com/brief")], Assert.Single(Sent()).Answers[^1].Files));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("hero.png", "img.viewer-picture")]
    [InlineData("take.mp4", "video.viewer-video")]
    [InlineData("theme.mp3", "audio.viewer-audio")]
    public async Task An_attached_file_opens_in_the_viewer_before_sending_and_the_answers_stay(string name, string selector)
    {
        StubBrowserViewer browser = new();
        Services.AddSingleton<IBrowserViewer>(browser);
        AttachmentView file = new(81, name, null, 2048, false, new PersonSummary(OMAR.Id, OMAR.Name, "omar@alnoor.example"), DefaultServerAnswers.POSTED);
        Server.Answer<IAttachmentService, AttachmentRun>(service => service.GetRunAsync(0, default), new AttachmentRun([file], null, null, null, true));
        _files.Answer.Add(new SentFile(name, 2048, 81));
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        page.Find("#question-6-attach-file").Change(name);
        IRenderedComponent<AttachmentViewer> viewer = Render<AttachmentViewer>(parameters => parameters.Add(shown => shown.Me, OMAR));

        await viewer.InvokeAsync(() => browser.Actions.Open(81));

        Assert.Equal("/api/app/attachments/81", viewer.Find(selector).GetAttribute("src"));
        Assert.Empty(viewer.FindAll("#viewer-copy-link"));
        await viewer.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Drafts, OMAR.Id)));
        Assert.Equal(2, Server.Sent<IAttachmentService, long>(service => service.GetRunAsync(0, default)).Count);
        viewer.Find("#viewer-close").Click();
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.Equal([new AnswerFile(name, 81)], Assert.Single(Sent()).Answers[^1].Files));
    }

    [Fact]
    public void The_same_link_added_twice_stands_twice_and_is_taken_off_one_at_a_time()
    {
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        AddLink();
        AddLink();
        Assert.Equal(2, page.FindAll("#question-6-files > li").Count);

        page.Find("#question-6-files > li button").Click();
        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([new AnswerFile("", Url: "https://example.com/brief")], Assert.Single(Sent()).Answers[^1].Files));

        void AddLink()
        {
            page.Find("#question-6-attach-link-url").Change("https://example.com/brief");
            page.Find("#question-6-attach-link-form").Submit();
        }
    }

    [Theory]
    [InlineData("en", "One of these files is no longer here. Remove it and attach it again.")]
    [InlineData("ar", "أحد هذه الملفات لم يعد موجودًا. أزله ثم أرفقه من جديد.")]
    public void A_file_the_server_no_longer_has_is_told_at_its_question(string code, string gone)
    {
        UseLanguage(code);
        _files.Answer.Add(new SentFile("hero.png", 3, 81));
        Server.Fault<IFormService, SentForm>(service => service.SendAsync(default!, default), new AnswersRefusedException([new AnswerRefusal(6, "Any pictures?", Refusal.AnswerFileGone)]));
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        page.Find("#question-6-attach-file").Change("hero.png");

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(gone, page.Find("#question-6-refusal").TextContent));
    }

    private IReadOnlyList<FormSubmission> Sent() => Server.Sent<IFormService, FormSubmission>(service => service.SendAsync(default!, default));

    private IRenderedComponent<FormPage> Show() =>
        Render<CascadingValue<SignedInPerson>>(parameters => parameters
            .Add(value => value.Value, OMAR)
            .AddChildContent<FormPage>(form => form.Add(page => page.Key, BANNER_KEY))).FindComponent<FormPage>();
}
