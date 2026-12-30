using Bunit;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>A project's Forms page and the page a Form is made on.</summary>
public sealed class FormMakingScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;
    private const long VIDEO = 72;

    private static readonly Guid BANNER_KEY = new("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01");
    private static readonly Guid VIDEO_KEY = new("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a02");

    private static readonly FormProject LAUNCH = new(DefaultServerAnswers.LAUNCH, "Launch", "Art", IsTakingAnswers: true);

    private static readonly FormBuilderView BANNER_FORM = new(BANNER, LAUNCH, "Banner request", "Hello", string.Empty, FormAudience.Nobody,
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.Date, FormAnswerPlace.RequestedDate, "When do you need it?", string.Empty, IsRequired: false),
    ], "When do you need it?")
    {
        LinkKey = BANNER_KEY,
    };

    private readonly StubBrowserElements _elements = new();

    public FormMakingScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default),
            new ProjectForms(LAUNCH, CanChange: true, [new FormSummary(BANNER, "Banner request", FormAudience.Nobody) { IntakeTeamName = "Art" }, new FormSummary(VIDEO, "طلب فيديو", FormAudience.Organisation) { LinkKey = VIDEO_KEY }]));
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM);
        Server.Answer<IFormService, FormContentForm, SavedForm>(service => service.SaveFormAsync(default!, default),
            content => new SavedForm(content.Saves + 1, content.Questions.Select((question, place) => new SavedFormQuestion(question.Id ?? 100 + place, new Dictionary<Guid, long>())).ToList()));
        Server.Answer<IFormService>(service => service.SetAudienceAsync(default!, default));
        Server.Answer<IFormService, long>(service => service.CreateFormAsync(default!, default), 73);
    }

    [Theory]
    [InlineData("en", "Forms")]
    [InlineData("ar", "النماذج")]
    public void Forms_opens_from_the_projects_menu(string code, string forms)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        page.Find("#project-actions-button").Click();

        Assert.Equal((forms, "/projects/1/forms"), (page.Find("#project-forms").TextContent.Trim(), page.Find("#project-forms").GetAttribute("href")));
    }

    [Theory]
    [InlineData("en", "Closed", "Open to everyone in the organisation", "Sends to Art's Intake", "Assigns nobody")]
    [InlineData("ar", "مغلق", "مفتوح لكل من في المنظمة", "يُرسل إلى طلبات فريق Art", "لا يُسند إلى أحد")]
    public void Whoever_changes_the_forms_sees_which_are_open_and_opens_and_closes_them(string code, string closed, string open, string sendsTo, string nobody)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectFormsPage> page = ShowForms();

        Assert.Equal((closed, open), (page.Find($"#form-state-{BANNER}").TextContent, page.Find($"#form-state-{VIDEO}").TextContent));
        Assert.Equal((sendsTo, nobody), (Flat(page.Find($"#form-target-{BANNER}").TextContent).Trim(), page.Find($"#form-target-{VIDEO}").TextContent.Trim()));
        Assert.Equal($"/projects/1/forms/{BANNER}", page.Find($"#form-{BANNER}").GetAttribute("href"));
        page.Find($"#form-actions-{BANNER}-button").Click();
        Assert.Empty(page.FindAll($"#form-visit-{BANNER}, #form-copy-{BANNER}"));
        page.Find($"#form-toggle-{BANNER}").Click();
        page.Find($"#form-actions-{VIDEO}-button").Click();
        Assert.Equal($"/forms/{VIDEO_KEY}", page.Find($"#form-visit-{VIDEO}").GetAttribute("href"));
        page.Find($"#form-toggle-{VIDEO}").Click();

        Assert.Equal([(BANNER, FormAudience.Organisation), (VIDEO, FormAudience.Nobody)], Server.Sent<IFormService, FormAudienceForm>(service => service.SetAudienceAsync(default!, default)).Select(form => (form.FormId, form.Audience)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Delete", "The form Banner request is deleted and its link takes no more answers.", "A workspace admin can restore it for 30 days.")]
    [InlineData("ar", "حذف", "يُحذف النموذج Banner request ولا يعود رابطه يستقبل إجابات.", "يستطيع مسؤول مساحة العمل استعادته خلال 30 يومًا.")]
    public void Deleting_a_form_asks_first_and_names_the_rules_that_use_it(string code, string delete, string told, string restorable)
    {
        UseLanguage(code);
        Server.AnswerOneRuleUse();
        Server.Answer<IFormService>(service => service.DeleteFormAsync(0, default));
        IRenderedComponent<ProjectFormsPage> page = ShowForms();
        page.Find($"#form-actions-{BANNER}-button").Click();
        Assert.Equal(delete, page.Find($"#form-delete-{BANNER}").TextContent.Trim());

        page.Find($"#form-delete-{BANNER}").Click();

        string words = Flat(page.Find($"#form-delete-{BANNER}-dialog").TextContent);
        Assert.Contains(told, words, StringComparison.Ordinal);
        Assert.Contains(restorable, words, StringComparison.Ordinal);
        page.AssertNamesRuleUse(Server, ($"form-delete-uses-{BANNER}-rules", RuleThing.Form, [BANNER]));
        Assert.Empty(Server.CallsTo<IFormService>(service => service.DeleteFormAsync(0, default)));
        AssertFitsAPhone(page);
        page.Find($"#form-delete-{BANNER}-confirm").Click();

        Assert.Equal([BANNER], Server.Sent<IFormService, long>(service => service.DeleteFormAsync(0, default)));
        Assert.Empty(page.FindAll($"#form-delete-{BANNER}"));
    }

    [Theory]
    [InlineData("en", "No open forms.")]
    [InlineData("ar", "لا توجد نماذج مفتوحة.")]
    public void Whoever_only_reads_the_project_gets_the_open_forms_to_fill_in_and_nothing_to_change(string code, string none)
    {
        UseLanguage(code);
        Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default), new ProjectForms(LAUNCH, CanChange: false, [new FormSummary(VIDEO, "Video", FormAudience.Organisation) { LinkKey = VIDEO_KEY }]));
        IRenderedComponent<ProjectFormsPage> page = ShowForms();

        Assert.Equal($"/forms/{VIDEO_KEY}", page.Find($"#form-{VIDEO}").GetAttribute("href"));
        Assert.Empty(page.FindAll("#create-form-open, .dropdown, [id^=form-state]"));

        Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default), new ProjectForms(LAUNCH, CanChange: false, []));
        Assert.Contains(none, ShowForms().Markup);
    }

    [Theory]
    [InlineData("en", "This project is completed or archived, so its forms take no answers.")]
    [InlineData("ar", "هذا المشروع مكتمل أو مؤرشف، لذا لا تستقبل نماذجه إجابات.")]
    public void The_forms_of_a_completed_or_archived_project_say_they_take_nothing(string code, string told)
    {
        UseLanguage(code);
        FormProject finished = LAUNCH with { IsTakingAnswers = false };
        Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default), new ProjectForms(finished, CanChange: true, []));
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM with { Project = finished });

        Assert.Equal(told, ShowForms().Find("#forms-take-nothing").TextContent);
        Assert.Equal(told, ShowBuilder().Find("#forms-take-nothing").TextContent);
    }

    [Theory]
    [InlineData("en", "A project can have at most 20 forms.")]
    [InlineData("ar", "لا يزيد المشروع على 20 نموذجًا.")]
    public void A_new_form_opens_to_be_made_and_the_21st_is_refused(string code, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectFormsPage> page = ShowForms();
        page.Find("#new-form-name").Change("Poster");
        Server.Refuse<IFormService, long>(service => service.CreateFormAsync(default!, default), Refusal.TooManyForms);

        page.Find("#create-form-form").Submit();

        Assert.Contains(refused, page.Find("#create-form-form").TextContent);
        Server.Answer<IFormService, long>(service => service.CreateFormAsync(default!, default), 73);
        page.Find("#create-form-form").Submit();
        page.WaitForAssertion(() => Assert.EndsWith("/projects/1/forms/73", Services.GetRequiredService<NavigationManager>().Uri));
        NewFormForm sent = Server.Sent<IFormService, NewFormForm>(service => service.CreateFormAsync(default!, default))[^1];
        Assert.Equal((DefaultServerAnswers.LAUNCH, "Poster"), (sent.ProjectId, sent.Name));
    }

    [Theory]
    [InlineData("en", "Art intake", "Whoever sends it", "Short text, Required, Name of the task")]
    [InlineData("ar", "طلبات فريق Art", "من يرسله", "نص قصير، مطلوب، اسم المهمة")]
    public void The_builder_shows_the_questions_beside_the_task_they_fill(string code, string assignee, string requester, string facts)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        Assert.Contains(assignee, Flat(page.Find("#form-task-assignee").TextContent));
        Assert.Contains(requester, page.Find("#form-task").TextContent);
        Assert.Equal(["What do you need?", "When do you need it?"], page.FindAll("#form-task .form-filler").Select(filler => filler.TextContent.Trim()));
        Assert.Contains(facts, page.Find("#form-questions li").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Questions", "The task")]
    [InlineData("ar", "الأسئلة", "المهمة")]
    public void Where_there_is_no_room_for_both_the_sides_are_tabs(string code, string questions, string task)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Assert.Equal([questions, task], page.FindAll("#form-side-tabs button").Select(tab => tab.TextContent));
        Assert.Equal(["form-task-side"], Behind());

        page.Find("#show-form-task").Click();

        Assert.Equal(["form-questions-side"], Behind());

        IEnumerable<string?> Behind() => page.FindAll(".form-side.is-behind").Select(side => side.Id);
    }

    [Theory]
    [InlineData("en", "Always required, because it names the task.")]
    [InlineData("ar", "مطلوب دائمًا، لأنه يسمّي المهمة.")]
    public void Pressing_a_question_opens_its_settings_and_the_one_that_names_the_task_stays_required(string code, string always)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-question-0").Click();

        Assert.Equal(always, page.Find("#question-always-required").TextContent);
        Assert.Empty(page.FindAll("#question-remove, #question-required, #question-kind"));
        Assert.True(page.Find("#question-up").HasAttribute("disabled"));
        page.FindAll("#form-task .form-filler")[1].Click();
        Assert.Equal("When do you need it?", page.Find("#question-label").GetAttribute("value"));
        Assert.Empty(page.FindAll("#question-kind"));
        page.Find("#question-required").Change(true);
        page.Find("#question-label").Change("By when?");
        Assert.Contains("By when?", page.Find("#form-questions").TextContent);
        Assert.Contains("By when?", page.Find("#form-task").TextContent);
        page.Find("#question-up").Click();
        page.Find("#form-builder").Submit();

        FormContentForm sent = Assert.Single(Saved());
        Assert.Equal([(2L, "By when?", true), (1L, "What do you need?", true)], sent.Questions.Select(question => (question.Id!.Value, question.Label, question.IsRequired)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "By when?", "Not asked")]
    [InlineData("ar", "متى تحتاجه؟", "لا يُسأل عنه")]
    public void The_question_for_the_Requested_date_is_removed_and_added_back(string code, string words, string notAsked)
    {
        UseLanguage(code);
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM with { RequestedDateQuestion = words });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#add-question").Click();
        Assert.Empty(page.FindAll("#add-question-requested-date"));
        Assert.Contains("add-question-menu", _elements.Shown);
        page.Find("#form-question-1").Click();

        page.Find("#question-remove").Click();

        Assert.Empty(page.FindAll("#question-pane"));
        Assert.Contains(notAsked, page.Find("#form-task").TextContent);
        Assert.Equal(words, page.Find("#add-question-requested-date").TextContent.Trim());
        page.Find("#add-question-requested-date").Click();
        Assert.Equal(words, page.Find("#question-label").GetAttribute("value"));
        page.Find("#form-builder").Submit();
        FormQuestionForm added = Assert.Single(Saved()).Questions[1];
        Assert.Equal((null, FormQuestionKind.Date, FormAnswerPlace.RequestedDate, false), (added.Id, added.Kind, added.Fills, added.IsRequired));
    }

    [Theory]
    [InlineData("en", "Question without words yet", "Write the words, up to 500 characters.", "Changes saved.")]
    [InlineData("ar", "سؤال بلا نص بعد", "اكتب النص في حدود 500 حرف.", "تم حفظ التغييرات.")]
    public void A_question_added_without_words_is_marked_and_opened_and_saved_once_it_has_them(string code, string without, string refused, string saved)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#add-question").Click();
        page.Find("#add-question-LongText").Click();
        Assert.Contains(without, page.Find("#form-questions").TextContent);
        page.Find("#close-question").Click();
        _elements.Focused.Clear();

        page.Find("#form-builder").Submit();

        Assert.Empty(Saved());
        Assert.Equal(refused, page.Find("#question-label-refusal").TextContent);
        Assert.Equal(["question-label"], _elements.Focused);
        page.Find("#question-label").Change("Tell us more");
        page.Find("#form-builder").Submit();
        Assert.Equal(saved, page.Find("#form-saved").TextContent);
        page.Find("#question-help").Change("Sizes and colours");
        Assert.Empty(page.FindAll("#form-saved"));
        page.Find("#form-builder").Submit();
        Assert.Equal([null, 102L], Saved().Select(content => content.Questions[2].Id));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("move")]
    [InlineData("type")]
    public void Changes_are_no_longer_said_to_be_saved_once_the_form_differs(string change)
    {
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();
        page.Find("#add-question").Click();
        page.Find("#form-builder").Submit();
        Assert.NotEmpty(page.FindAll("#form-saved"));

        Change(page, change);

        Assert.Empty(page.FindAll("#form-saved"));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("move")]
    [InlineData("type")]
    public void Changes_made_while_the_form_is_being_saved_are_not_said_to_be_saved(string change)
    {
        TaskCompletionSource<SavedForm> saving = Server.HoldNext<IFormService, SavedForm>(service => service.SaveFormAsync(default!, default));
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();
        page.Find("#add-question").Click();
        page.Find("#form-builder").Submit();

        Change(page, change);
        saving.SetResult(new SavedForm(1, [new SavedFormQuestion(1, new Dictionary<Guid, long>()), new SavedFormQuestion(2, new Dictionary<Guid, long>())]));

        page.WaitForAssertion(() => Assert.False(page.Find("#form-builder .form-submit").HasAttribute("disabled")));
        Assert.Empty(page.FindAll("#form-saved"));
        page.Find("#form-builder").Submit();
        page.WaitForAssertion(() => Assert.Equal(change != "add", page.FindAll("#form-saved").Count == 1));
    }

    [Fact]
    public void A_question_turned_into_a_heading_is_no_longer_required()
    {
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#add-question").Click();
        page.Find("#add-question-Number").Click();
        page.Find("#question-label").Change("How many?");
        page.Find("#question-required").Change(true);

        page.Find("#question-kind").Change(((int)FormQuestionKind.Heading).ToString());

        Assert.Empty(page.FindAll("#question-required, #question-fills"));
        page.Find("#form-builder").Submit();
        FormQuestionForm heading = Assert.Single(Saved()).Questions[2];
        Assert.Equal((FormQuestionKind.Heading, "How many?", false), (heading.Kind, heading.Label, heading.IsRequired));
    }

    [Theory]
    [InlineData("en", "A form can have at most 100 questions and headings.")]
    [InlineData("ar", "لا يزيد النموذج على 100 سؤال وعنوان.")]
    public void The_101st_question_is_refused(string code, string refused)
    {
        UseLanguage(code);
        IEnumerable<FormQuestionView> more = Enumerable.Range(3, Form.MAX_QUESTIONS - 1)
            .Select(id => new FormQuestionView(id, FormQuestionKind.Number, FormAnswerPlace.Unlinked, $"Number {id}", string.Empty, IsRequired: false));
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM with { Questions = [.. BANNER_FORM.Questions, .. more] });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-builder").Submit();

        Assert.Contains(refused, page.Find("#form-questions-side").TextContent);
        Assert.Empty(Saved());
    }

    [Theory]
    [InlineData("en", "Closed", "Enter the form's name.")]
    [InlineData("ar", "مغلق", "أدخل اسم النموذج.")]
    public void The_forms_settings_open_and_close_it_and_hold_the_text_for_after_sending(string code, string closed, string nameless)
    {
        UseLanguage(code);
        Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), BANNER_FORM with { Audience = FormAudience.Organisation });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-settings").Click();

        Assert.StartsWith(closed, page.Find("label:has(#form-audience-Nobody)").TextContent.Trim());
        Assert.True(page.Find("#form-audience-Organisation").HasAttribute("checked"));
        Assert.EndsWith($"/forms/{BANNER_KEY}", page.Find("#form-link").GetAttribute("value"));
        page.Find("#form-after-sending").Change("Thank you");
        page.Find("#form-audience-Nobody").Change("on");
        Assert.Equal(FormAudience.Nobody, Assert.Single(Server.Sent<IFormService, FormAudienceForm>(service => service.SetAudienceAsync(default!, default))).Audience);
        Assert.Equal("Thank you", page.Find("#form-after-sending").GetAttribute("value"));
        page.Find("#form-name").Change(" ");
        page.Find("#form-builder").Submit();
        Assert.Equal(nameless, page.Find("#form-name-refusal").TextContent);
        page.Find("#form-name").Change("Banners");
        page.Find("#form-builder").Submit();
        Assert.Equal(("Banners", "Hello", "Thank you"), Saved().Select(content => (content.Name, content.Introduction, content.AfterSending)).Single());
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Only the lead and Dispatchers of the owning team, or of a team above it, make, change and delete its forms.")]
    [InlineData("ar", "لا ينشئ نماذج الفريق المالك ولا يغيّرها ولا يحذفها إلا قائده وموزّعوه، أو قائد فريق أعلى منه وموزّعوه.")]
    public void Whoever_may_not_change_the_form_is_told_so(string code, string told)
    {
        UseLanguage(code);
        Server.Refuse<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), Refusal.FormChangeNotAllowed);

        Assert.Equal(told, ShowBuilder().Find("h1").TextContent.Trim());
    }

    private static void Change(IRenderedComponent<FormBuilderPage> page, string change)
    {
        switch (change)
        {
            case "add":
                page.Find("#add-question-Number").Click();
                break;
            case "remove":
                page.Find("#question-remove").Click();
                break;
            case "move":
                page.Find("#question-up").Click();
                break;
            default:
                page.Find("#question-label").Input("By wh");
                break;
        }
    }

    private IReadOnlyList<FormContentForm> Saved() => Server.Sent<IFormService, FormContentForm>(service => service.SaveFormAsync(default!, default));

    private IRenderedComponent<ProjectFormsPage> ShowForms() => Render<ProjectFormsPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<FormBuilderPage> ShowBuilder() =>
        Render<FormBuilderPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.FormId, BANNER));
}
