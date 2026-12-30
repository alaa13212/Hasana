using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Forms;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Forms;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The page a Form is filled in on, and what tells of Forms afterwards.</summary>
public sealed class FormFillingScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;

    private static readonly Guid BANNER_KEY = new("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01");

    private static readonly SignedInPerson OMAR = new(9, "Omar Haddad", false, HasLetterShortcuts: true);
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private static readonly OpenFormView BANNER_FORM = new(BANNER, BANNER_KEY, 1, "طلب لافتة", "<p>Hello <strong>there</strong></p>",
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", "In a few words", IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.Date, FormAnswerPlace.RequestedDate, "When do you need it?", string.Empty, IsRequired: true),
        new FormQuestionView(3, FormQuestionKind.Heading, FormAnswerPlace.Unlinked, "المقاسات", "بالمتر", IsRequired: false),
        new FormQuestionView(4, FormQuestionKind.Number, FormAnswerPlace.Unlinked, "How wide?", string.Empty, IsRequired: false),
        new FormQuestionView(5, FormQuestionKind.LongText, FormAnswerPlace.Unlinked, "Anything else?", string.Empty, IsRequired: true),
    ]);

    private readonly StubBrowserElements _elements = new();

    public FormFillingScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), BANNER_FORM);
        Server.Answer<IFormService, SentForm>(service => service.SendAsync(default!, default), new SentForm(44, "شكرًا لك"));
    }

    [Theory]
    [InlineData("en", "You send this as Omar Haddad", "(optional)")]
    [InlineData("ar", "ترسل هذا باسم Omar Haddad", "(اختياري)")]
    public void The_forms_own_words_keep_their_direction_among_Hasanas(string code, string sentAs, string optional)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();

        Assert.Equal(sentAs, page.Find("#form-sent-as").TextContent);
        Assert.Equal(["طلب لافتة", "المقاسات"], page.FindAll("h1 bdi[dir=auto], h2 bdi[dir=auto]").Select(words => words.TextContent));
        Assert.Contains("<strong>there</strong>", page.Find("#introduction").InnerHtml);
        Assert.DoesNotContain(optional, page.Find("label[for=question-1]").TextContent);
        Assert.Contains("In a few words", page.Find("label[for=question-1]").TextContent);
        Assert.Contains(optional, page.Find("label[for=question-4]").TextContent);
        Assert.NotNull(page.Find("#question-5-field.has-long-label > .editor-head > .editor-bar + #question-5-label"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This one needs an answer.", "Pick today or a later day.")]
    [InlineData("ar", "هذا السؤال يحتاج إلى إجابة.", "اختر اليوم أو يومًا بعده.")]
    public void Send_marks_everything_missing_or_wrong_at_once_and_goes_to_the_first(string code, string missing, string past)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        page.Find("#question-1").Change("A banner");
        page.Find("#question-1").Change(" ");
        Pick(page, "2026-12-07");
        Assert.Empty(page.FindAll("[role=alert]"));

        page.Find("#fill-form").Submit();

        Assert.Equal([missing, past, missing], new[] { 1, 2, 5 }.Select(id => page.Find($"#question-{id}-refusal").TextContent));
        Assert.Equal(["question-1"], _elements.Focused);
        Assert.Empty(Sent());
        Assert.Contains("invalid", page.Find("#question-2").ClassList);
        page.Find("#question-1").Change("A banner");
        Assert.Empty(page.FindAll("#question-1-refusal"));
        page.Find("#fill-form").Submit();
        Assert.Equal(["question-1", "question-2"], _elements.Focused);
    }

    [Theory]
    [InlineData("en", "This one needs an answer.", "Pick today or a later day.")]
    [InlineData("ar", "هذا السؤال يحتاج إلى إجابة.", "اختر اليوم أو يومًا بعده.")]
    public void Answers_the_server_refuses_are_marked_each_with_its_reason_and_the_first_gets_focus(string code, string missing, string past)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        Fill(page);
        Server.Fault<IFormService, SentForm>(service => service.SendAsync(default!, default), new AnswersRefusedException(
            [new AnswerRefusal(2, "When do you need it?", Refusal.RequestedDateInPast), new AnswerRefusal(5, "Anything else?", Refusal.MissingAnswer)]));

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(["question-2"], _elements.Focused));
        Assert.Equal([past, missing], page.FindAll("[role=alert]").Select(mark => mark.TextContent.Trim()));
        Assert.Equal([past, missing], new[] { 2, 5 }.Select(id => page.Find($"#question-{id}-refusal").TextContent));
        Pick(page, "2026-12-10");
        Assert.Empty(page.FindAll("#question-2-refusal"));
        Assert.NotEmpty(page.FindAll("#question-5-refusal"));
    }

    [Theory]
    [InlineData("en", "Such as 1h 30m", "Write hours and minutes, such as 1h 30m, 1.5h or 90m.")]
    [InlineData("ar", "مثل 1 س 30 د", "اكتب الساعات والدقائق، مثل 1 س 30 د أو 1.5 س أو 90 د.")]
    public void A_duration_is_answered_as_hours_and_minutes(string code, string example, string unreadable)
    {
        UseLanguage(code);
        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default),
            BANNER_FORM with { Questions = [BANNER_FORM.Questions[0], new FormQuestionView(6, FormQuestionKind.Duration, FormAnswerPlace.Unlinked, "How long?", string.Empty, IsRequired: true)] });
        IRenderedComponent<FormPage> page = Show();
        Assert.Equal(example, page.Find("#question-6").GetAttribute("placeholder"));
        page.Find("#question-1").Change("A banner");
        page.Find("#question-6").Change("soon");

        page.Find("#fill-form").Submit();
        Assert.Contains(unreadable, page.Find("#fill-form").TextContent, StringComparison.Ordinal);
        Assert.Empty(Sent());
        page.Find("#question-6").Change("90m");
        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(5400, Assert.Single(Sent()).Answers[1].Seconds));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_calendar_of_a_date_question_is_called_by_the_questions_words(string code)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();

        page.Find("#question-2").Click();

        Assert.Equal("When do you need it?", page.Find("#question-2-menu[role=dialog]").GetAttribute("aria-label"));
        Assert.Equal("When do you need it?", page.Find("label[for=question-2]").TextContent.Trim());
    }

    [Fact]
    public void A_mark_stays_while_the_mouse_button_is_down()
    {
        IRenderedComponent<FormPage> page = Show();
        page.Find("#fill-form").Submit();

        page.Find("#question-2").MouseDown();
        page.Find("#question-1").Change("A banner");
        Assert.NotEmpty(page.FindAll("#question-1-refusal"));

        page.Find("#question-2").MouseUp();
        Assert.Empty(page.FindAll("#question-1-refusal"));
        Assert.NotEmpty(page.FindAll("#question-2-refusal"));
    }

    [Theory]
    [InlineData("en", "Sent", "Open the task", "Send another")]
    [InlineData("ar", "أُرسل", "فتح المهمة", "إرسال آخر")]
    public void After_sending_the_forms_text_the_task_and_another_form_show(string code, string done, string openTask, string another)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        Fill(page);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(done, page.Find("#form-sent h2").TextContent.Trim()));
        Assert.Equal("شكرًا لك", page.Find("#form-sent [dir=auto]").TextContent);
        Assert.Equal((openTask, Home.PathOf(44)), (page.Find("#open-sent-task").TextContent, page.Find("#open-sent-task").GetAttribute("href")));
        Assert.Contains("form-sent", _elements.Focused);
        FormSubmission sent = Assert.Single(Sent());
        Assert.Equal((BANNER_KEY, 1), (sent.Key, sent.Version));
        Assert.Equal([(1L, "A banner", null, null), (2L, null, null, new DateOnly(2026, 12, 9)), (4L, null, 2.5m, null), (5L, "**Red**", null, null)],
            sent.Answers.Select(answer => (answer.QuestionId, answer.Text, answer.Number, answer.Date)));
        AssertFitsAPhone(page);
        Assert.Equal(another, page.Find("#send-another").TextContent.Trim());
        page.Find("#send-another").Click();
        page.WaitForAssertion(() => Assert.True(string.IsNullOrEmpty(page.Find("#question-1").GetAttribute("value"))));
    }

    [Theory]
    [InlineData("en", "This form was changed while you were filling it in.", true)]
    [InlineData("ar", "تغيّر هذا النموذج أثناء تعبئته", true)]
    [InlineData("en", "This form was changed while you were filling it in.", false)]
    public void A_form_changed_meanwhile_shows_its_new_questions_at_Send_and_keeps_the_answers(string code, string told, bool isFilled)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        if (isFilled)
            Fill(page);
        else
            page.Find("#question-1").Change("A banner");

        Server.Answer<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default),
            BANNER_FORM with { Version = 2, Questions = [BANNER_FORM.Questions[0], new FormQuestionView(6, FormQuestionKind.ShortText, FormAnswerPlace.Unlinked, "Which colour?", string.Empty, IsRequired: true)] });
        Server.Refuse<IFormService, SentForm>(service => service.SendAsync(default!, default), Refusal.FormChanged);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.StartsWith(told, page.Find("#form-changed").TextContent));
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
        Assert.Contains("Which colour?", page.Find("label[for=question-6]").TextContent);
        Assert.Empty(page.FindAll("#question-5, [role=alert]"));
        Server.Answer<IFormService, SentForm>(service => service.SendAsync(default!, default), new SentForm(44, string.Empty));
        page.Find("#question-6").Change("Red");
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.Equal((2, 2), (Sent()[^1].Version, Sent()[^1].Answers.Count)));
    }

    [Theory]
    [InlineData("en", "You have sent this form too many times in the last hour. Try again later.")]
    [InlineData("ar", "أرسلت هذا النموذج مرات كثيرة خلال الساعة الماضية. حاول مرة أخرى لاحقًا.")]
    public void A_form_sent_too_often_says_to_try_later_and_keeps_the_answers_for_that(string code, string told)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        Fill(page);
        Server.Refuse<IFormService, SentForm>(service => service.SendAsync(default!, default), Refusal.FormSentTooOften);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(told, page.Find("#fill-form [role=alert]").TextContent));
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
        Server.Answer<IFormService, SentForm>(service => service.SendAsync(default!, default), new SentForm(44, string.Empty));
        page.Find("#fill-form").Submit();
        page.WaitForAssertion(() => Assert.NotNull(page.Find("#form-sent")));
    }

    [Theory]
    [InlineData("en", "This form is closed and takes no answers now.")]
    [InlineData("ar", "هذا النموذج مغلق ولا يستقبل إجابات الآن.")]
    public void A_form_closed_meanwhile_says_so_and_keeps_the_answers_and_a_closed_one_shows_that_line_alone(string code, string closed)
    {
        UseLanguage(code);
        IRenderedComponent<FormPage> page = Show();
        Fill(page);
        Server.Refuse<IFormService, SentForm>(service => service.SendAsync(default!, default), Refusal.FormClosed);

        page.Find("#fill-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(closed, page.Find("#fill-form").TextContent));
        Assert.Equal("A banner", page.Find("#question-1").GetAttribute("value"));
        Server.Refuse<IFormService, OpenFormView>(service => service.GetOpenFormAsync(Guid.Empty, default), Refusal.FormClosed);
        IRenderedComponent<FormPage> late = Show();
        Assert.Equal(closed, late.Find("h1").TextContent.Trim());
        Assert.Empty(late.FindAll("form"));
    }

    [Theory]
    [InlineData("en", "created the task through the form “Banner request”", "created the task through a form")]
    [InlineData("ar", "أنشأ المهمة عبر النموذج «Banner request»", "أنشأ المهمة عبر نموذج")]
    public void A_tasks_history_names_the_form_it_was_made_through_or_says_a_form(string code, string named, string hidden)
    {
        UseLanguage(code);
        Assert.Contains(named, Sentence("Banner request"));
        Assert.EndsWith(hidden, Sentence(null).TrimEnd());

        string Sentence(string? form) =>
            Flat(Render<ActivitySentence>(parameters => parameters.Add(sentence => sentence.Entry,
                new ActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.CreatedThroughForm, null, form, null))).Find("*").ParentElement!.TextContent);
    }

    [Theory]
    [InlineData("en", "made the form “Banner”", "changed the form “Banner”", "opened the form “Banner” to everyone in the organisation", "closed the form “Banner”", "opened the form “Banner” to anyone with the link", "replaced the link of the form “Banner”", "deleted the form “Banner”", "restored the form “Banner”")]
    [InlineData("ar", "أنشأ النموذج «Banner»", "غيّر النموذج «Banner»", "فتح النموذج «Banner» لكل من في المنظمة", "أغلق النموذج «Banner»", "فتح النموذج «Banner» لكل من لديه الرابط", "استبدل رابط النموذج «Banner»", "حذف النموذج «Banner»", "استعاد النموذج «Banner»")]
    public void Project_activity_tells_what_happened_to_a_form(string code, params string[] told)
    {
        UseLanguage(code);
        ProjectActivityKind[] kinds = [ProjectActivityKind.FormMade, ProjectActivityKind.FormChanged, ProjectActivityKind.FormOpened, ProjectActivityKind.FormClosed, ProjectActivityKind.FormOpenedToAnyone, ProjectActivityKind.FormLinkReplaced, ProjectActivityKind.FormDeleted, ProjectActivityKind.FormRestored];
        ProjectActivityView[] latest = kinds
            .Select((kind, index) => new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED.AddMinutes(-index), kind, null, null) { ToLabelOrName = "Banner" }).ToArray();

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters.Add(shown => shown.ProjectId, 1).Add(shown => shown.Latest, latest));

        Assert.Equal(told.Select(words => $"Mona Al-Saud {words}"), list.FindAll(".activity-text").Select(line => Flat(line.TextContent)));
    }

    [Theory]
    [InlineData("en", "made the form “Banner” send to Film's Intake", "made the form “Banner” assign nobody")]
    [InlineData("ar", "جعل النموذج «Banner» يُرسل إلى طلبات فريق Film", "جعل النموذج «Banner» لا يُسند إلى أحد")]
    public void Project_activity_tells_where_a_form_came_to_send(string code, string sendsTo, string nobody)
    {
        UseLanguage(code);
        ProjectActivityView[] latest = new[] { "Film", null }.Select(team =>
            new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.FormTargetChanged, null, null) { FromLabelOrName = "Banner", ToLabelOrName = team }).ToArray();

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters.Add(shown => shown.ProjectId, 1).Add(shown => shown.Latest, latest));

        Assert.Equal(new[] { sendsTo, nobody }.Select(words => $"Mona Al-Saud {words}"), list.FindAll(".activity-text").Select(line => Flat(line.TextContent)));
    }

    [Theory]
    [InlineData("en", "Someone outside")]
    [InlineData("ar", "شخص من الخارج")]
    public void Someone_without_an_account_is_named_as_someone_outside(string code, string outside)
    {
        UseLanguage(code);

        Assert.Equal(outside, Render<ActorName>(parameters => parameters.Add(name => name.Actor, ActorSummary.Of(null, ActorKind.Outside))).Markup.Trim());
        AttachmentView link = new(1, "Mood board", "https://example.com/board", 0, HasSmallCopy: false, null, DefaultServerAnswers.POSTED);
        Assert.Contains(outside, Render<AttachmentFacts>(parameters => parameters.Add(facts => facts.Attachment, link)).Markup);
    }

    [Theory]
    [InlineData("en", "Outside")]
    [InlineData("ar", "خارجي")]
    public void An_Outside_request_says_so_beside_its_name(string code, string outside)
    {
        UseLanguage(code);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.BARE_TASK_DETAIL with { IsOutside = true });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        Assert.Equal(outside, pane.Find(".task-pane-title #task-outside").TextContent);
    }

    private static void Pick(IRenderedComponent<FormPage> page, string day)
    {
        page.Find("#question-2").Click();
        page.Find($"[data-date='{day}']").Click();
    }

    private static void Fill(IRenderedComponent<FormPage> page)
    {
        page.Find("#question-1").Change("A banner");
        Pick(page, "2026-12-09");
        page.Find("#question-4").Change("2.5");
        page.Find("#question-5").Input("**Red**");
    }

    private IReadOnlyList<FormSubmission> Sent() => Server.Sent<IFormService, FormSubmission>(service => service.SendAsync(default!, default));

    private IRenderedComponent<FormPage> Show() =>
        Render<CascadingValue<SignedInPerson>>(parameters => parameters
            .Add(value => value.Value, OMAR)
            .AddChildContent<FormPage>(form => form.Add(page => page.Key, BANNER_KEY))).FindComponent<FormPage>();
}
