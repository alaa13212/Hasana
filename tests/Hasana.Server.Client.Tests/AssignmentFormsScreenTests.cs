using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Forms;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The dialog that offers a team's Forms as a task is assigned to it.</summary>
public sealed class AssignmentFormsScreenTests : LocalisedContextBase
{
    private const string DIALOG = "#assignment-form";

    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly OfferedForm BANNER = new(71, "Banner request", 5, "Art") { LinkKey = new Guid("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01") };
    private static readonly OfferedForm VIDEO = new(72, "طلب فيديو", 5, "Art") { LinkKey = new Guid("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a02") };
    private static readonly AssignTaskForm TO_ART = new() { TaskId = 21, PersonId = MONA.Id, TeamId = 5, IsNoticeHeld = true };

    private static readonly OpenFormView BANNER_FORM = new OpenFormView(BANNER.Id, BANNER.LinkKey, 1, BANNER.Name, string.Empty,
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.Date, FormAnswerPlace.RequestedDate, "When do you need it?", string.Empty, IsRequired: true),
        new FormQuestionView(3, FormQuestionKind.ShortText, FormAnswerPlace.Unlinked, "What size?", string.Empty, IsRequired: true),
    ]).On(new FilledTask(new DateOnly(2026, 12, 20), false));

    private readonly StubBrowserElements _elements = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));
    private readonly List<AssignTaskForm> _assigned = new();
    private int _sentTimes;

    public AssignmentFormsScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<IBrowserDocument>(new StubBrowserDocument());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<TimeProvider>(_clock);
        Offer(BANNER);
        Open(BANNER_FORM);
        AnswerSending(string.Empty);
    }

    [Theory]
    [InlineData("en", "The task keeps its name. Your answers go below its description.", "Send", "Send without a form", "Cancel")]
    [InlineData("ar", "تحتفظ المهمة باسمها، وتوضع إجاباتك أسفل وصفها.", "إرسال", "إرسال دون نموذج", "إلغاء")]
    public void The_only_form_opens_at_once_and_sends_the_answers_with_the_person_picked(string code, string hint, params string[] buttons)
    {
        UseLanguage(code);
        IRenderedComponent<AssignmentForms> dialog = Assign();

        Assert.Equal(["assignment-form"], _elements.OpenedDialogs);
        Assert.Equal("\u2068Banner request\u2069", Flat(dialog.Find($"{DIALOG}-title").TextContent));
        Assert.Contains(hint, dialog.Find(DIALOG).TextContent);
        Assert.Equal(buttons, dialog.FindAll(".form-buttons .btn").Select(button => button.TextContent.Trim()));
        Assert.Empty(dialog.FindAll("#question-1, #more-readers"));
        AssertFitsAPhone(dialog);

        dialog.Find("#question-3").Change("A3");
        dialog.Find("#fill-form").Submit();

        dialog.WaitForAssertion(() => Assert.Equal(1, _sentTimes));
        TaskFormSubmission sent = Assert.Single(Sent());
        Assert.Equal((21, 8, false), (sent.TaskId, sent.PersonId, sent.HasConfirmedReaders));
        Assert.Equal([(2L, null, new DateOnly(2026, 12, 20)), (3L, "A3", null)], sent.Answers.Answers.Select(answer => (answer.QuestionId, answer.Text, answer.Date)));
        Assert.Equal(["assignment-form"], _elements.ClosedDialogs);
        Assert.Empty(dialog.FindAll(DIALOG));
        Assert.Empty(_assigned);
    }

    [Theory]
    [InlineData("en", "What do you need from \u2068Art\u2069?", "Other forms")]
    [InlineData("ar", "ماذا تحتاج من \u2068Art\u2069؟", "نماذج أخرى")]
    public void One_of_several_forms_is_chosen_first_and_another_can_be(string code, string question, string others)
    {
        UseLanguage(code);
        Offer(BANNER, VIDEO);
        IRenderedComponent<AssignmentForms> dialog = Assign();

        Assert.Equal(question, Flat(dialog.Find($"{DIALOG}-title").TextContent));
        Assert.Equal(["Banner request", "طلب فيديو"], dialog.FindAll("#assignment-form-choices bdi").Select(name => name.TextContent));
        Assert.NotNull(dialog.Find("#send-without-form"));
        AssertFitsAPhone(dialog);
        dialog.Find("#assignment-form-71").Click();

        Assert.Equal("\u2068Banner request\u2069", Flat(dialog.Find($"{DIALOG}-title").TextContent));
        Assert.Equal(others, dialog.Find("#other-forms").TextContent.Trim());
        dialog.Find("#other-forms").Click();

        Assert.Equal(question, Flat(dialog.Find($"{DIALOG}-title").TextContent));
        Assert.Equal(["assignment-form-fill", "assignment-form-71"], _elements.Focused);
        Assert.Empty(_assigned);
    }

    [Fact]
    public void Send_without_a_form_assigns_as_asked_and_closing_assigns_nothing()
    {
        IRenderedComponent<AssignmentForms> dialog = Assign();
        dialog.Find("#send-without-form").Click();

        Assert.Same(TO_ART, Assert.Single(_assigned));
        Assert.Empty(dialog.FindAll(DIALOG));

        AssignOn(dialog);
        Assert.Equal((DIALOG[1..], "close"), (dialog.Find("#assignment-form-cancel").GetAttribute("commandfor"), dialog.Find("#assignment-form-cancel").GetAttribute("command")));
        dialog.Find(DIALOG).TriggerEvent("onclose", EventArgs.Empty);

        Assert.Empty(dialog.FindAll(DIALOG));
        Assert.Single(_assigned);
        Assert.Empty(Sent());
    }

    [Theory]
    [InlineData("en", "20 Dec", "The task's Requester sets this date.", "No requested date")]
    [InlineData("ar", "20 ديسمبر", "يحدد طالب المهمة هذا التاريخ.", "لا تاريخ مطلوب")]
    public void A_date_the_Requester_settles_is_shown_and_not_asked(string code, string day, string why, string none)
    {
        UseLanguage(code);
        Open(BANNER_FORM.On(new FilledTask(new DateOnly(2026, 12, 20), true)));
        IRenderedComponent<AssignmentForms> dialog = Assign();

        Assert.Contains(day, dialog.Find("#question-2").TextContent);
        Assert.Contains(why, dialog.Find("#question-2").TextContent);
        Assert.Empty(dialog.FindAll("#question-2 button, button#question-2"));
        dialog.Find("#question-3").Change("A3");
        dialog.Find("#fill-form").Submit();
        dialog.WaitForAssertion(() => Assert.Equal([3L], Assert.Single(Sent()).Answers.Answers.Select(answer => answer.QuestionId)));

        Open(BANNER_FORM.On(new FilledTask(null, true)));
        AssignOn(dialog);
        Assert.Contains(none, dialog.Find("#question-2").TextContent);
    }

    [Theory]
    [InlineData("en", "Sending this form lets more people read the task", "Send again to confirm that.")]
    [InlineData("ar", "إرسال هذا النموذج يتيح لأشخاص أكثر قراءة المهمة", "أرسل من جديد لتأكيد ذلك.")]
    public void Sending_that_lets_more_people_read_the_task_says_so_first(string code, string warning, string again)
    {
        UseLanguage(code);
        IRenderedComponent<AssignmentForms> dialog = Assign();
        dialog.Find("#question-3").Change("A3");
        Server.Refuse<ITaskFormService, SentForm>(service => service.SendAsync(default!, default), Refusal.MoreReadersNotConfirmed);
        Open(BANNER_FORM.On(new FilledTask(new DateOnly(2026, 12, 20), false) { HasMoreReaders = true }));

        dialog.Find("#fill-form").Submit();

        dialog.WaitForAssertion(() => Assert.StartsWith(warning, dialog.Find("#more-readers").TextContent));
        Assert.Contains(again, dialog.Find("#fill-form").TextContent);
        Assert.Equal("A3", dialog.Find("#question-3").GetAttribute("value"));
        AnswerSending(string.Empty);
        dialog.Find("#fill-form").Submit();
        dialog.WaitForAssertion(() => Assert.Equal([false, true], Sent().Select(sent => sent.HasConfirmedReaders)));
    }

    [Fact]
    public void What_the_form_says_after_sending_stays_until_the_dialog_is_closed()
    {
        AnswerSending("شكرًا لك");
        IRenderedComponent<AssignmentForms> dialog = Assign();
        dialog.Find("#question-3").Change("A3");
        dialog.Find("#fill-form").Submit();

        dialog.WaitForAssertion(() => Assert.Equal("شكرًا لك", dialog.Find("#form-sent [dir=auto]").TextContent));
        Assert.Equal(1, _sentTimes);
        Assert.Empty(dialog.FindAll("#send-another, #fill-form"));
        Assert.Contains("form-sent", _elements.Focused);
        Assert.Empty(_elements.ClosedDialogs);
    }

    [Fact]
    public void A_form_changed_meanwhile_shows_its_new_questions_and_keeps_the_answers()
    {
        IRenderedComponent<AssignmentForms> dialog = Assign();
        dialog.Find("#question-3").Change("A3");
        Open(BANNER_FORM with { Version = 2, Questions = [BANNER_FORM.Questions[1], new FormQuestionView(6, FormQuestionKind.ShortText, FormAnswerPlace.Unlinked, "Which colour?", string.Empty, IsRequired: true)] });
        Server.Refuse<ITaskFormService, SentForm>(service => service.SendAsync(default!, default), Refusal.FormChanged);

        dialog.Find("#fill-form").Submit();

        dialog.WaitForAssertion(() => Assert.NotNull(dialog.Find("#form-changed")));
        Assert.Equal("A3", dialog.Find("#question-3").GetAttribute("value"));
        Assert.NotNull(dialog.Find("#question-6"));
    }

    [Fact]
    public void A_form_that_cannot_be_opened_says_why_and_leaves_the_others()
    {
        Offer(BANNER, VIDEO);
        Server.Refuse<ITaskFormService, OpenFormView>(service => service.GetFormAsync(default!, default), Refusal.FormClosed);
        IRenderedComponent<AssignmentForms> dialog = Assign();

        dialog.Find("#assignment-form-71").Click();

        dialog.WaitForAssertion(() => Assert.Equal("This form is closed and takes no answers now.", dialog.Find("[role=alert]").TextContent.Trim()));
        Assert.Equal(2, dialog.FindAll("#assignment-form-choices button").Count);
    }

    [Fact]
    public void Without_a_form_to_offer_or_while_they_cannot_be_read_the_assignment_is_made_at_once()
    {
        Offer();
        IRenderedComponent<AssignmentForms> dialog = Assign();
        Assert.Single(_assigned);

        Server.Refuse<ITaskFormService, IReadOnlyList<OfferedForm>>(service => service.GetAssignmentFormsAsync(default!, default), Refusal.AssigneeNotInTeam);
        AssignOn(dialog);
        Assert.Equal(2, _assigned.Count);

        Server.Hold<ITaskFormService, IReadOnlyList<OfferedForm>>(service => service.GetAssignmentFormsAsync(default!, default));
        Task waiting = dialog.InvokeAsync(() => dialog.Instance.AssignAsync(TO_ART));
        Assert.Equal(2, _assigned.Count);
        _clock.Advance(AssignmentForms.READ_LIMIT);
        dialog.WaitForAssertion(() => Assert.True(waiting.IsCompletedSuccessfully));

        Assert.Equal(3, _assigned.Count);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public void Picking_a_person_in_the_Task_pane_offers_the_forms_of_their_team_before_it_assigns()
    {
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, DefaultServerAnswers.SETUP_TASK));
        pane.WaitForElement("#task-assignee");

        pane.Pick("task-assignee", 1);

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find(DIALOG)));
        Assert.Empty(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        AssignmentFormsQuery asked = Assert.Single(Server.Sent<ITaskFormService, AssignmentFormsQuery>(service => service.GetAssignmentFormsAsync(default!, default)));
        Assert.Equal(DefaultServerAnswers.SETUP_TASK, asked.TaskId);
        Assert.NotNull(asked.PersonId);
    }

    [Theory]
    [InlineData("en", "filled in the form “Banner request”", "filled in a form", "changed the field “Channel” from “Print” to “Web”")]
    [InlineData("ar", "عبّأ النموذج «Banner request»", "عبّأ نموذجًا", "غيّر الحقل «Channel» من «Print» إلى «Web»")]
    public void The_history_names_the_form_or_says_a_form_and_keeps_the_value_a_field_had(string code, string named, string hidden, string replaced)
    {
        UseLanguage(code);
        ActivityView entry = new(MONA.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.FormFilledIn, null, "Banner request", null);

        Assert.EndsWith(named, Sentence(entry));
        Assert.EndsWith(hidden, Sentence(entry with { To = null }));
        Assert.EndsWith(replaced, Sentence(entry with { Kind = ActivityKind.FieldSet, From = "Channel", To = "Web", Replaced = "Print" }));
        Assert.True(FeedEntry.Of(entry).IsMain);

        string Sentence(ActivityView told) =>
            Flat(Render<ActivitySentence>(parameters => parameters.Add(sentence => sentence.Entry, told)).Find("*").ParentElement!.TextContent).TrimEnd();
    }

    private void Offer(params OfferedForm[] forms) =>
        Server.Answer<ITaskFormService, IReadOnlyList<OfferedForm>>(service => service.GetAssignmentFormsAsync(default!, default), forms);

    private void Open(OpenFormView form) => Server.Answer<ITaskFormService, OpenFormView>(service => service.GetFormAsync(default!, default), form);

    private void AnswerSending(string afterwards) => Server.Answer<ITaskFormService, SentForm>(service => service.SendAsync(default!, default), new SentForm(21, afterwards));

    private IReadOnlyList<TaskFormSubmission> Sent() => Server.Sent<ITaskFormService, TaskFormSubmission>(service => service.SendAsync(default!, default));

    private IRenderedComponent<AssignmentForms> Assign()
    {
        IRenderedComponent<AssignmentForms> dialog = Render<AssignmentForms>(parameters => parameters
            .Add(component => component.OnAssign, _assigned.Add)
            .Add(component => component.OnSent, () => _sentTimes++));
        AssignOn(dialog);
        return dialog;
    }

    private static void AssignOn(IRenderedComponent<AssignmentForms> dialog) => dialog.InvokeAsync(() => dialog.Instance.AssignAsync(TO_ART)).GetAwaiter().GetResult();
}
