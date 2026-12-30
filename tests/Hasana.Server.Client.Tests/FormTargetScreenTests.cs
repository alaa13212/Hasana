using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Forms;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Choosing on the page a Form is made on where its tasks go: to a team's Intake or nobody, and in which section.</summary>
public sealed class FormTargetScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;
    private const long ART = 5;
    private const long FILM = 6;
    private const long WEB = 31;
    private const long PRINT = 32;

    private static readonly FormProject LAUNCH = new(DefaultServerAnswers.LAUNCH, "Launch", "Art", IsTakingAnswers: true) { TeamId = ART };

    /// <summary>What names the task, a single choice and yes or no, neither of which picks the section.</summary>
    private static readonly FormBuilderView BANNER_FORM = new(BANNER, LAUNCH, "Banner request", string.Empty, string.Empty, FormAudience.Nobody,
    [
        new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true),
        new FormQuestionView(2, FormQuestionKind.SingleChoice, FormAnswerPlace.Unlinked, "Which channel?", string.Empty, IsRequired: false)
        {
            Options = [new FormOptionView(21, "Web"), new FormOptionView(22, "Poster")],
        },
        new FormQuestionView(3, FormQuestionKind.YesNo, FormAnswerPlace.Unlinked, "New screen?", string.Empty, IsRequired: false)
        {
            Options = [new FormOptionView(31, string.Empty, true), new FormOptionView(32, string.Empty, false)],
        },
    ], "When do you need it?")
    {
        Teams = [new FilterChoice(ART, "Art"), new FilterChoice(FILM, "Film")],
        Places = new FormTaskPlaces([], [], CanAddFields: true) { Sections = [new FilterChoice(WEB, "Web work"), new FilterChoice(PRINT, "Print work")] },
    };

    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _changes = new();

    public FormTargetScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_changes);
        Answer(BANNER_FORM);
        Server.Answer<IFormService, FormContentForm, SavedForm>(service => service.SaveFormAsync(default!, default),
            content => new SavedForm(content.Saves + 1, content.Questions.Select((question, place) => new SavedFormQuestion(question.Id ?? 100 + place, new Dictionary<Guid, long>())).ToList()));
    }

    [Theory]
    [InlineData("en", "People without an account can add only links here, not files, because this install has no malware scanner.")]
    [InlineData("ar", "لا يستطيع من ليس لديهم حساب إضافة ملفات هنا، بل روابط فقط، لأن هذا التثبيت بلا فاحص للبرمجيات الخبيثة.")]
    public async Task A_question_for_files_says_why_people_outside_can_add_only_links(string code, string told)
    {
        UseLanguage(code);
        FormBuilderView open = BANNER_FORM with
        {
            Audience = FormAudience.Anyone,
            CanOpenToAnyone = true,
            Questions = [BANNER_FORM.Questions[0], new FormQuestionView(4, FormQuestionKind.Files, FormAnswerPlace.Attachments, "Any pictures?", string.Empty, IsRequired: true)],
        };

        Assert.Equal(told, OpenFilesQuestion(open).Find("#question-links-only").TextContent);
        await DisposeComponentsAsync();
        Assert.Empty(OpenFilesQuestion(open with { CanTakeOutsideFiles = true }).FindAll("#question-links-only"));
        await DisposeComponentsAsync();
        Assert.Empty(OpenFilesQuestion(open with { Audience = FormAudience.Organisation }).FindAll("#question-links-only"));
    }

    [Theory]
    [InlineData("en", "Anyone with the link can read this form’s text, questions and options.", "A form open to anyone sends only to its own team’s Intake or to nobody.", "Replace the link?", "The link used until now stops working at once")]
    [InlineData("ar", "يستطيع كل من لديه الرابط قراءة نص هذا النموذج وأسئلته وخياراته.", "لا يُرسل النموذج المفتوح للجميع إلا إلى طلبات فريقه، أو لا يُسند إلى أحد.", "هل تريد استبدال الرابط؟", "يتوقف الرابط المستخدم حتى الآن فورًا")]
    public void A_form_open_to_anyone_warns_keeps_its_target_asks_for_name_and_email_and_gets_a_new_link(string code, string warning, string kept, string title, string stops)
    {
        UseLanguage(code);
        Guid replaced = new("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a02");
        FormBuilderView open = BANNER_FORM with { Audience = FormAudience.Anyone, CanOpenToAnyone = true, LinkKey = new Guid("5f1c7f0e-52a5-4b52-9b4e-1f1c2f5a7a01") };
        Answer(open);
        Server.Answer<IFormService, Guid>(service => service.ReplaceLinkAsync(0, default), replaced);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();

        Assert.Equal((warning, kept), (page.Find("#form-public-warning").TextContent, page.Find("#form-target-kept").TextContent));
        page.Find("#form-target").Click();
        Assert.Equal(2, page.FindAll("#form-target-options .picker-option").Count);
        page.Find("#form-name-ask").Change("1");
        page.Find("#form-email-ask").Change("2");
        page.Find("#form-builder").Submit();
        FormContentForm saved = Assert.Single(Server.Sent<IFormService, FormContentForm>(service => service.SaveFormAsync(default!, default)));
        Assert.Equal((ContactAsk.Optional, ContactAsk.NotAsked), (saved.NameAsk, saved.EmailAsk));

        Assert.Contains(title, page.Find("#replace-form-link-dialog").TextContent);
        Assert.Contains(stops, page.Find("#replace-form-link-dialog").TextContent);
        Assert.Null(page.Find("#replace-form-link-dialog").Closest("form"));
        Answer(open with { LinkKey = replaced });
        page.Find("#replace-form-link-confirm").Click();
        page.WaitForAssertion(() => Assert.EndsWith($"/forms/{replaced}", page.Find("#form-link").GetAttribute("value")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Film is retired, so tasks go to nobody until you choose another place.")]
    [InlineData("ar", "الفريق Film موقوف، لذا لا تُسند المهام إلى أحد حتى تختار مكانًا آخر.")]
    public void A_retired_team_is_named_where_it_was_picked_and_not_offered(string code, string told)
    {
        UseLanguage(code);
        Answer(BANNER_FORM with { Target = new FormTarget(FILM), Teams = [new FilterChoice(ART, "Art"), new FilterChoice(FILM, "Film") { IsRetired = true }] });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();

        Assert.Equal(told, page.Find("#form-target-retired").TextContent);
        page.Find("#form-target").Click();
        Assert.Equal(2, page.FindAll("#form-target-options .picker-option").Count);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Film was deleted, so tasks go to nobody until you choose another place.")]
    [InlineData("ar", "حُذف الفريق Film، لذا لا تُسند المهام إلى أحد حتى تختار مكانًا آخر.")]
    public void A_deleted_team_is_named_where_it_was_picked_until_someone_picks_again_even_nobody(string code, string told)
    {
        UseLanguage(code);
        Answer(BANNER_FORM with { Target = FormTarget.InPlaceOf(FILM), DeletedTeamName = "Film", Teams = [new FilterChoice(ART, "Art")] });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();
        Assert.Equal(told, page.Find("#form-target-deleted").TextContent);
        AssertFitsAPhone(page);

        page.Find("#form-target").Click();
        page.Find("#form-target-option-1").Click();

        Assert.Empty(page.FindAll("#form-target-deleted"));
        Assert.Equal(FormTarget.NOBODY, Save(page).Target);
    }

    [Theory]
    [InlineData("en", false, null, "To open forms to anyone with the link, a workspace admin has to allow it in the organisation settings.")]
    [InlineData("ar", false, null, "لفتح النماذج لكل من لديه الرابط، يجب أن يسمح مسؤول مساحة العمل بذلك في إعدادات المنظمة.")]
    [InlineData("en", true, FILM, "A form open to anyone sends only to its own team’s Intake or to nobody.")]
    [InlineData("ar", true, FILM, "لا يُرسل النموذج المفتوح للجميع إلا إلى طلبات فريقه، أو لا يُسند إلى أحد.")]
    public void Opening_to_anyone_is_offered_only_where_it_is_allowed_and_says_why_not(string code, bool isAllowed, long? teamId, string why)
    {
        UseLanguage(code);
        Answer(BANNER_FORM with { CanOpenToAnyone = isAllowed, Target = new FormTarget(teamId) });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();

        Assert.Empty(page.FindAll("#form-audience-Anyone, #form-public-warning, #form-name-ask"));
        Assert.Equal(why, page.Find("#form-public-hint").TextContent);
    }

    [Fact]
    public void A_form_is_opened_to_anyone_from_its_settings()
    {
        Answer(BANNER_FORM with { CanOpenToAnyone = true });
        Server.Answer<IFormService>(service => service.SetAudienceAsync(default!, default));
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();
        Assert.Empty(page.FindAll("#form-public-hint, #form-public-warning"));

        page.Find("#form-audience-Anyone").Change("on");

        FormAudienceForm sent = Assert.Single(Server.Sent<IFormService, FormAudienceForm>(service => service.SetAudienceAsync(default!, default)));
        Assert.Equal((BANNER, FormAudience.Anyone), (sent.FormId, sent.Audience));
    }

    [Theory]
    [InlineData("en", "A workspace admin turned off forms open to anyone, so for now people must sign in to fill this in.")]
    [InlineData("ar", "أوقف مسؤول مساحة العمل النماذج المفتوحة للجميع، لذا يلزم تسجيل الدخول لتعبئة هذا النموذج حاليًا.")]
    public void A_public_form_says_that_people_sign_in_while_the_organisation_has_public_forms_off(string code, string told)
    {
        UseLanguage(code);
        Answer(BANNER_FORM with { Audience = FormAudience.Anyone });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-settings").Click();

        Assert.Equal(told, page.Find("#form-public-warning").TextContent);
        Assert.True(page.Find("#form-audience-Anyone").HasAttribute("checked"));
    }

    [Theory]
    [InlineData("en", "Art intake", "Nobody yet", "Film intake", "Art's lead and Dispatchers are told of each task in their Inbox.")]
    [InlineData("ar", "طلبات فريق Art", "لا أحد بعد", "طلبات فريق Film", "يُبلَّغ قائد فريق Art وموزّعوه بكل مهمة في الوارد.")]
    public void The_task_goes_to_the_own_teams_Intake_nobody_or_another_teams_and_to_no_person(string code, string own, string nobody, string film, string told)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Assert.Contains(own, Flat(page.Find("#form-task-assignee").TextContent));

        page.Find("#change-task-target").Click();
        page.Find("#form-target").Click();

        Assert.Equal([own, nobody, film], page.FindAll("#form-target-options .picker-option").Select(option => Flat(option.TextContent).Trim()));
        page.Find("#form-target-option-1").Click();
        Assert.Equal(told, Flat(page.Find("#form-target-hint").TextContent).Trim());
        Assert.Contains(nobody, page.Find("#form-task-assignee").TextContent);
        AssertFitsAPhone(page);
        page.Find("#form-target").Click();
        page.Find("#form-target-option-2").Click();
        Assert.Empty(page.FindAll("#form-target-hint"));
        Assert.Contains(film, Flat(page.Find("#form-task-assignee").TextContent));
        Assert.Equal(new FormTarget(FILM), Save(page).Target);
    }

    [Theory]
    [InlineData("en", "No section", "Section")]
    [InlineData("ar", "بلا قسم", "القسم")]
    public void The_task_goes_in_the_section_picked(string code, string none, string label)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Assert.Contains(none, page.Find("#form-task-section").TextContent);

        page.Find("#change-task-section").Click();

        Assert.Contains("form-section", _elements.Focused);
        Assert.Contains(label, page.Find("label:has(#form-section)").TextContent);
        Assert.Equal([none, "Web work", "Print work"], page.FindAll("#form-section option").Select(option => option.TextContent));
        page.Find("#form-section").Change("2");
        Assert.Contains("Print work", page.Find("#form-task-section").TextContent);
        Assert.Equal(PRINT, Save(page).SectionId);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No", "The form's own section", "Section, when the answer names none", "Chooses the section", "Yes")]
    [InlineData("ar", "لا", "قسم النموذج نفسه", "القسم، إن لم تحدده الإجابة", "يختار القسم", "نعم")]
    public void One_single_choice_or_yes_or_no_question_picks_the_section_instead(string code, string no, string own, string otherwise, string fact, string yes)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();
        Assert.Equal([no, "Which channel?", "New screen?"], page.FindAll("#form-section-question option").Select(option => option.TextContent));

        page.Find("#form-section-question").Change("1");

        Assert.Contains(otherwise, page.Find("label:has(#form-section)").TextContent);
        Assert.Equal([own, "Web work", "Print work"], page.FindAll("#answer-section-0 option").Select(option => option.TextContent));
        page.Find("#answer-section-0").Change("1");
        Assert.Contains("Which channel?", page.Find("#form-task-section").TextContent);
        Assert.Contains(fact, page.Find("#form-questions > li:nth-child(2)").TextContent);
        AssertFitsAPhone(page);

        page.Find("#form-question-1").Click();
        page.Find("#answer-section-1").Change("2");
        FormQuestionForm saved = Save(page).Questions[1];
        Assert.True(saved.IsSectionPicker);
        Assert.Equal([WEB, PRINT], saved.Options.Select(option => option.SectionId!.Value));

        page.Find("#form-settings").Click();
        page.Find("#form-section-question").Change("2");
        Assert.Contains(yes, page.Find("#form-answer-sections").TextContent);
        Assert.Equal([false, false, true], Save(page).Questions.Select(question => question.IsSectionPicker));
    }

    [Fact]
    public async Task A_section_deleted_meanwhile_leaves_the_form_being_changed()
    {
        UseLanguage("en");
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();
        page.Find("#form-section").Change("1");
        page.Find("#form-section-question").Change("1");
        page.Find("#answer-section-0").Change("1");
        page.Find("#answer-section-1").Change("2");
        Answer(BANNER_FORM with { Places = BANNER_FORM.Places with { Sections = [new FilterChoice(PRINT, "Print work")] } });

        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        FormContentForm saved = Save(page);
        Assert.Null(saved.SectionId);
        Assert.Equal([null, PRINT], saved.Questions[1].Options.Select(option => option.SectionId));
    }

    [Theory]
    [InlineData("en", "A section is missing", "A removed section", "No section", "The form's own section")]
    [InlineData("ar", "قسم مفقود", "قسم أُزيل", "بلا قسم", "قسم النموذج نفسه")]
    public void A_form_and_a_question_whose_section_is_gone_say_so_until_another_choice_is_made(string code, string missing, string gone, string none, string own)
    {
        UseLanguage(code);
        FormQuestionView channel = BANNER_FORM.Questions[1] with { IsSectionPicker = true, Options = [new FormOptionView(21, "Web") { HasLostSection = true }, new FormOptionView(22, "Poster") { SectionId = PRINT }] };
        Answer(BANNER_FORM with { HasLostSection = true, Questions = [BANNER_FORM.Questions[0], channel] });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Assert.Equal(missing, page.Find("#form-section-missing").TextContent);
        Assert.Equal(missing, page.Find("#form-questions .field-missing").TextContent);
        Assert.Equal((true, true), (Save(page).HasLostSection, Save(page).Questions[1].Options[0].HasLostSection));

        page.Find("#form-settings").Click();
        Assert.Equal([gone, none, "Web work", "Print work"], page.FindAll("#form-section option").Select(option => option.TextContent));
        Assert.Equal([gone, own, "Web work", "Print work"], page.FindAll("#answer-section-0 option").Select(option => option.TextContent));
        AssertFitsAPhone(page);
        page.Find("#form-section").Change("1");
        page.Find("#answer-section-0").Change("2");

        Assert.Empty(page.FindAll(".field-missing, #form-section-missing"));
        FormContentForm saved = Save(page);
        Assert.Equal((false, null), (saved.HasLostSection, saved.SectionId));
        Assert.Equal((false, WEB), (saved.Questions[1].Options[0].HasLostSection, saved.Questions[1].Options[0].SectionId));
    }

    [Fact]
    public async Task The_last_section_gone_stays_marked_until_the_person_lets_go_of_it()
    {
        UseLanguage("en");
        FormQuestionView channel = BANNER_FORM.Questions[1] with { IsSectionPicker = true, Options = [new FormOptionView(21, "Web") { SectionId = WEB }, new FormOptionView(22, "Poster")] };
        FormBuilderView picking = BANNER_FORM with { SectionId = WEB, Questions = [BANNER_FORM.Questions[0], channel] };
        Answer(picking);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Answer(picking with { SectionId = null, HasLostSection = true, Places = BANNER_FORM.Places with { Sections = [] } });

        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.NotEmpty(page.FindAll("#form-section-missing"));
        Assert.NotEmpty(page.FindAll("#form-questions .field-missing"));
        page.Find("#form-question-1").Click();
        page.Find("#answer-section-0").Change("1");
        page.Find("#form-settings").Click();
        page.Find("#form-section").Change("1");
        Assert.Empty(page.FindAll(".field-missing, #form-section-missing"));
    }

    [Fact]
    public async Task A_section_put_back_returns_to_the_options_that_lost_it_unless_another_was_chosen_here()
    {
        UseLanguage("en");
        FormQuestionView channel = BANNER_FORM.Questions[1] with { IsSectionPicker = true, Options = [new FormOptionView(21, "Web") { SectionId = WEB }, new FormOptionView(22, "Poster") { SectionId = WEB }] };
        FormBuilderView picking = BANNER_FORM with { Questions = [BANNER_FORM.Questions[0], channel] };
        Answer(picking);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Answer(picking with
        {
            Questions = [BANNER_FORM.Questions[0], channel with { Options = channel.Options.Select(option => option with { SectionId = null, HasLostSection = true }).ToList() }],
            Places = BANNER_FORM.Places with { Sections = [new FilterChoice(PRINT, "Print work")] },
        });
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
        Assert.NotEmpty(page.FindAll("#form-section-missing"));
        page.Find("#form-question-1").Click();
        page.Find("#answer-section-1").Change("2");
        Answer(picking);

        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.Empty(page.FindAll(".field-missing, #form-section-missing"));
        Assert.Equal([(WEB, false), (PRINT, false)], Save(page).Questions[1].Options.Select(option => (option.SectionId ?? 0, option.HasLostSection)));
    }

    [Theory]
    [InlineData("en", "Applies at once", "Applies once you save", "What people read once they have sent the form. Those signed in also get a link to their task.")]
    [InlineData("ar", "يسري فورًا", "يسري بعد الحفظ", "ما يقرؤه الناس بعد إرسال النموذج. ومن سجّل الدخول يجد أيضًا رابط مهمته.")]
    public void The_settings_that_apply_at_once_stand_apart_from_those_that_wait_for_the_save(string code, string atOnce, string onSave, string hint)
    {
        UseLanguage(code);
        Answer(BANNER_FORM with { Audience = FormAudience.Anyone, CanOpenToAnyone = true, CanBeOffered = true });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-settings").Click();

        Assert.Equal((atOnce, onSave), (page.Find("#form-settings-at-once h3").TextContent, page.Find("#form-settings-on-save h3").TextContent));
        Assert.All(["#form-audience-Anyone", "#form-link", "#form-offer"], control => Assert.NotNull(page.Find($"#form-settings-at-once {control}")));
        Assert.All(["#form-name-ask", "#form-pace-OnePage", "#form-target", "#form-section", "#form-naming", "#form-after-sending"], control => Assert.NotNull(page.Find($"#form-settings-on-save {control}")));
        Assert.Contains(hint, page.Find("#form-settings-on-save").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task A_target_someone_else_saved_meanwhile_is_kept_unless_it_was_changed_here()
    {
        UseLanguage("en");
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        Answer(BANNER_FORM with { Target = FormTarget.NOBODY });
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
        Assert.Equal(FormTarget.NOBODY, Save(page).Target);

        page.Find("#change-task-target").Click();
        page.Find("#form-target").Click();
        page.Find("#form-target-option-2").Click();
        Answer(BANNER_FORM);
        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.Equal(new FormTarget(FILM), Save(page).Target);
    }

    [Fact]
    public async Task Deleting_the_last_section_ends_an_answer_picking_one()
    {
        UseLanguage("en");
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();
        page.Find("#form-section-question").Change("1");
        Answer(BANNER_FORM with { Places = BANNER_FORM.Places with { Sections = [] } });

        await page.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        Assert.DoesNotContain("Chooses the section", page.Find("#form-questions").TextContent);
        Assert.DoesNotContain(Save(page).Questions, question => question.IsSectionPicker);
    }

    [Fact]
    public void A_project_without_sections_offers_none()
    {
        UseLanguage("en");
        Answer(BANNER_FORM with { Places = new FormTaskPlaces([], [], CanAddFields: true) });
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#form-settings").Click();

        Assert.Empty(page.FindAll("#form-section, #form-section-question, #form-task-section"));
    }

    private void Answer(FormBuilderView form) => Server.Answer<IFormService, FormBuilderView>(service => service.GetFormAsync(0, default), form);

    /// <summary>Saves the Form on <paramref name="page" /> and answers what was sent last.</summary>
    private FormContentForm Save(IRenderedComponent<FormBuilderPage> page)
    {
        page.Find("#form-builder").Submit();
        return Server.Sent<IFormService, FormContentForm>(service => service.SaveFormAsync(default!, default))[^1];
    }

    private IRenderedComponent<FormBuilderPage> OpenFilesQuestion(FormBuilderView form)
    {
        Answer(form);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-question-1").Click();
        return page;
    }

    private IRenderedComponent<FormBuilderPage> ShowBuilder() =>
        Render<FormBuilderPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.FormId, BANNER));
}
