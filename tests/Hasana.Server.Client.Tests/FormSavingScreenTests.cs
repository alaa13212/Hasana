using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Changes;
using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Forms;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a Form's builder tells of saves, its Preview, and copies of Forms.</summary>
public sealed class FormSavingScreenTests : LocalisedContextBase
{
    private const long BANNER = 71;

    private static readonly FormProject LAUNCH = new(DefaultServerAnswers.LAUNCH, "Launch", "Art", IsTakingAnswers: true);

    private readonly StubBrowserElements _elements = new();

    private FormBuilderView _form = new(BANNER, LAUNCH, "Banner request", string.Empty, "Thanks", FormAudience.Nobody,
        [new FormQuestionView(1, FormQuestionKind.ShortText, FormAnswerPlace.Name, "What do you need?", string.Empty, IsRequired: true)], "When do you need it?")
    {
        Saves = 1,
        LastSave = new LastSave("Mona", TemplateAnswers.CHANGED),
    };

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private IReadOnlyList<FormContentForm> Saved => Server.Sent<IFormService, FormContentForm>(service => service.SaveFormAsync(default!, default));

    private IReadOnlyList<CopyFormForm> Copies => Server.Sent<IFormService, CopyFormForm>(service => service.CopyFormAsync(default!, default));

    public FormSavingScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<IFormService, long, FormBuilderView>(service => service.GetFormAsync(0, default), _ => _form);
        Server.Answer<IFormService, FormContentForm, OpenFormView>(service => service.PreviewFormAsync(default!, default), content => OpenFormView.Of(content, string.Empty));
        Server.Answer<IFormService, long>(service => service.CopyFormAsync(default!, default), 90);
        Server.Answer<IFormService, ProjectForms>(service => service.GetFormsAsync(0, default), new ProjectForms(LAUNCH, CanChange: true, [new FormSummary(BANNER, "Banner request", FormAudience.Nobody)]));
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Dispatcher, TeamRight.Dispatch)));
        AnswerSaves();
    }

    [Theory]
    [InlineData("en", 1, "Made by Mona,")]
    [InlineData("en", 2, "Changed by Mona,")]
    [InlineData("ar", 1, "أُنشئ بواسطة Mona،")]
    [InlineData("ar", 2, "آخر تعديل بواسطة Mona،")]
    public void The_builder_tells_who_changed_the_form_last_or_who_made_it(string code, int saves, string told)
    {
        UseLanguage(code);
        _form = _form with { Saves = saves };

        Assert.StartsWith(told, Unmarked(Flat(ShowBuilder().Find("#last-change").TextContent)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("en", "Omar saved this form")]
    [InlineData("ar", "حُفظ هذا النموذج بواسطة Omar")]
    public void A_save_over_someone_elses_asks_first_and_again_after_a_third(string code, string who)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-name").Change("Mine");
        SaveElsewhere(2, "Omar");
        page.Find("#form-builder").Submit();
        Assert.StartsWith(who, Flat(page.Find("#form-saved-meanwhile span").TextContent), StringComparison.Ordinal);
        AssertFitsAPhone(page);

        SaveElsewhere(3, "Huda");
        page.Find("#save-mine").Click();
        Assert.Contains("Huda", page.Find("#form-saved-meanwhile").TextContent);
        AnswerSaves();
        page.Find("#save-mine").Click();

        Assert.Equal([(1, "Mine"), (2, "Mine"), (3, "Mine")], Saved.Select(content => (content.Saves, content.Name)));
        Assert.Empty(page.FindAll("#form-saved-meanwhile"));
    }

    [Fact]
    public void Seeing_theirs_drops_the_changes_made_here()
    {
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-name").Change("Mine");
        SaveElsewhere(2, "Omar");
        page.Find("#form-builder").Submit();
        _form = _form with { Name = "Theirs" };

        page.Find("#see-theirs").Click();

        Assert.Equal("Theirs", page.Find("#form-name").GetAttribute("value"));
        Navigation.NavigateTo("/projects");
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Theory]
    [InlineData("en", "This form does not exist.")]
    [InlineData("ar", "هذا النموذج غير موجود.")]
    public void A_form_deleted_meanwhile_is_not_saved_and_that_is_said(string code, string gone)
    {
        UseLanguage(code);
        Server.Refuse<IFormService, SavedForm>(service => service.SaveFormAsync(default!, default), Refusal.UnknownForm);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-name").Change("Mine");

        page.Find("#form-builder").Submit();

        Assert.Contains(gone, page.Find(".form-save-bar").TextContent);
        Assert.Empty(page.FindAll("#form-saved"));
    }

    [Theory]
    [InlineData("en", "Leave without saving?")]
    [InlineData("ar", "المغادرة دون حفظ؟")]
    public void Leaving_a_changed_form_asks_first_and_a_saved_one_does_not(string code, string asks)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-name").Change("Mine");

        Navigation.NavigateTo("/projects");
        Assert.Equal(["leave-unsaved-dialog"], _elements.OpenedDialogs);
        Assert.Equal(asks, page.Find("#leave-unsaved-dialog-title").TextContent);
        page.Find("#leave-unsaved-stay").Click();
        page.Find("#form-builder").Submit();
        Navigation.NavigateTo("/projects");

        Assert.Single(_elements.OpenedDialogs);
        Assert.EndsWith("/projects", Navigation.Uri);
    }

    [Fact]
    public void Leaving_after_opening_a_form_to_others_asks_nothing()
    {
        Server.Answer<IFormService>(service => service.SetAudienceAsync(default!, default));
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#form-settings").Click();

        Assert.Throws<MissingEventHandlerException>(() => page.Find("#form-audience-Organisation").Input("on"));
        page.Find("#form-audience-Organisation").Change("on");
        Navigation.NavigateTo("/projects");

        Assert.Single(Server.Sent<IFormService, FormAudienceForm>(service => service.SetAudienceAsync(default!, default)));
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Theory]
    [InlineData("en", "One page", "One question at a time")]
    [InlineData("ar", "صفحة واحدة", "سؤال واحد في كل مرة")]
    public void The_editor_chooses_the_pace(string code, string page, string question)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> builder = ShowBuilder();
        builder.Find("#form-settings").Click();
        Assert.StartsWith(page, builder.Find("label:has(#form-pace-OnePage)").TextContent.Trim(), StringComparison.Ordinal);
        Assert.StartsWith(question, builder.Find("label:has(#form-pace-OneQuestionAtATime)").TextContent.Trim(), StringComparison.Ordinal);
        Assert.True(builder.Find("#form-pace-OnePage").HasAttribute("checked"));

        builder.Find("#form-pace-OneQuestionAtATime").Change("on");
        builder.Find("#form-builder").Submit();

        Assert.Equal(FormPace.OneQuestionAtATime, Assert.Single(Saved).Pace);
        AssertFitsAPhone(builder);
    }

    [Theory]
    [InlineData("en", "Nothing you fill in is sent or saved", "take only links here")]
    [InlineData("ar", "فلا يُرسل ما تعبئه ولا يُحفظ", "إلا الروابط")]
    public void The_preview_is_filled_to_the_end_with_the_unsaved_questions_and_sends_nothing(string code, string nothing, string links)
    {
        UseLanguage(code);
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();
        page.Find("#add-question").Click();
        page.Find("#add-question-Files").Click();
        page.Find("#question-label").Change("Any pictures?");

        page.Find("#preview-form").Click();
        Assert.Equal(["form-preview"], _elements.OpenedDialogs);
        IElement preview = page.Find("#form-preview");
        Assert.Contains("Any pictures?", preview.TextContent);
        Assert.Contains(nothing, page.Find("#preview-note").TextContent);
        Assert.Contains(links, page.Find("#preview-note").TextContent);
        Assert.Empty(page.FindAll("#form-preview input[type=file]"));
        AssertFitsAPhone(page);
        page.Find("#fill-form").Submit();
        Assert.NotEmpty(page.FindAll("#question-1-refusal"));
        page.Find("#form-preview #question-1").Change("A banner");
        page.Find("#fill-form").Submit();

        Assert.Contains("Thanks", page.Find("#form-sent").TextContent);
        Assert.Empty(Server.Sent<IFormService, FormSubmission>(service => service.SendAsync(default!, default)));
        Assert.Empty(Saved);
    }

    [Fact]
    public void The_preview_of_a_form_open_to_anyone_asks_for_a_name_and_email()
    {
        _form = _form with { Audience = FormAudience.Anyone, EmailAsk = ContactAsk.NotAsked };
        IRenderedComponent<FormBuilderPage> page = ShowBuilder();

        page.Find("#preview-form").Click();

        Assert.NotEmpty(page.FindAll("#form-preview #sender-name"));
        Assert.Empty(page.FindAll("#form-preview #sender-email"));
    }

    [Theory]
    [InlineData("en", "Duplicate", "Banner request (copy)")]
    [InlineData("ar", "تكرار", "Banner request (نسخة)")]
    public void A_form_is_duplicated_from_its_menu(string code, string duplicate, string name)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectFormsPage> page = ShowForms();
        page.Find($"#form-actions-{BANNER}-button").Click();
        Assert.Equal(duplicate, page.Find($"#form-duplicate-{BANNER}").TextContent.Trim());

        page.Find($"#form-duplicate-{BANNER}").Click();

        CopyFormForm copy = Assert.Single(Copies);
        Assert.Equal((BANNER, DefaultServerAnswers.LAUNCH, name), (copy.FormId, copy.ProjectId, Unmarked(copy.Name)));
        Assert.Empty(page.FindAll($"#form-duplicate-{BANNER}"));
    }

    [Fact]
    public void A_copy_of_a_form_is_listed_before_the_server_answers_and_goes_when_it_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<long> copying = Server.Hold<IFormService, long>(service => service.CopyFormAsync(default!, default));
        IRenderedComponent<ProjectFormsPage> page = ShowForms();
        page.Find($"#form-actions-{BANNER}-button").Click();

        page.Find($"#form-duplicate-{BANNER}").Click();

        Assert.Contains("Banner request (copy)", page.Markup, StringComparison.Ordinal);
        copying.SetException(new RefusedException(Refusal.UnknownForm));
        page.WaitForAssertion(() => Assert.DoesNotContain("Banner request (copy)", page.Markup, StringComparison.Ordinal));
        Assert.NotEmpty(page.FindAll("[role=alert]"));
    }

    [Theory]
    [InlineData("en", "Copy to another project", "A project can have at most")]
    [InlineData("ar", "نسخ إلى مشروع آخر", "لا يزيد المشروع على")]
    public void A_form_is_copied_to_another_project_and_the_copy_opens(string code, string copyElsewhere, string full)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectFormsPage> page = ShowForms();
        page.Find($"#form-actions-{BANNER}-button").Click();
        Assert.Equal(copyElsewhere, page.Find($"#form-copy-elsewhere-{BANNER}").TextContent.Trim());

        page.Find($"#form-copy-elsewhere-{BANNER}").Click();
        Assert.Equal(["copy-form"], _elements.OpenedDialogs);
        Assert.Equal(["أفكار"], page.OptionsOf("copy-form-project"));
        AssertFitsAPhone(page);
        Server.Refuse<IFormService, long>(service => service.CopyFormAsync(default!, default), Refusal.TooManyForms);
        page.Find("#copy-form-form").Submit();
        Assert.Contains(full, page.Find("#copy-form").TextContent);
        Server.Answer<IFormService, long>(service => service.CopyFormAsync(default!, default), 90);
        page.Find("#copy-form-form").Submit();

        Assert.Equal((BANNER, DefaultServerAnswers.IDEAS, "Banner request"), (Copies[^1].FormId, Copies[^1].ProjectId, Copies[^1].Name));
        Assert.EndsWith($"/projects/{DefaultServerAnswers.IDEAS}/forms/90", Navigation.Uri);
    }

    [Theory]
    [InlineData("en", "There is no other project you can make forms in.")]
    [InlineData("ar", "لا يوجد مشروع آخر يمكنك إنشاء نماذج فيه.")]
    public void Whoever_may_make_forms_in_no_other_project_is_told_so(string code, string none)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), DefaultServerAnswers.PROJECTS.Where(project => project.Id == DefaultServerAnswers.LAUNCH).ToList());
        IRenderedComponent<ProjectFormsPage> page = ShowForms();

        AskWhereToCopy(page);

        Assert.Equal(none, page.Find("#copy-form-nowhere").TextContent);
        Assert.Empty(page.FindAll("#copy-form-form"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Your projects could not be loaded.")]
    [InlineData("ar", "تعذّر تحميل مشاريعك.")]
    public void Projects_that_cannot_be_read_leave_the_forms_as_they_are(string code, string told)
    {
        UseLanguage(code);
        Server.Fault<ITeamService, TeamList>(service => service.GetTeamsAsync(default), new HttpRequestException());
        IRenderedComponent<ProjectFormsPage> page = ShowForms();

        AskWhereToCopy(page);

        Assert.StartsWith(told, page.Find("#copy-form-nowhere").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(page.FindAll($"#form-{BANNER}"));
    }

    private static void AskWhereToCopy(IRenderedComponent<ProjectFormsPage> page)
    {
        page.Find($"#form-actions-{BANNER}-button").Click();
        page.Find($"#form-copy-elsewhere-{BANNER}").Click();
    }

    /// <summary><paramref name="text" /> without the marks that keep its direction.</summary>
    private static string Unmarked(string text) => text.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    private void AnswerSaves() => Server.Answer<IFormService, FormContentForm, SavedForm>(service => service.SaveFormAsync(default!, default), content =>
        new SavedForm(content.Saves + 1, content.Questions.Select((question, place) => new SavedFormQuestion(question.Id ?? 100 + place, new Dictionary<Guid, long>())).ToList()));

    /// <summary>Has <paramref name="name" /> save the Form as its save numbered <paramref name="saves" />.</summary>
    private void SaveElsewhere(int saves, string name)
    {
        _form = _form with { Saves = saves, LastSave = new LastSave(name, TemplateAnswers.CHANGED) };
        Server.Refuse<IFormService, SavedForm>(service => service.SaveFormAsync(default!, default), Refusal.FormSavedMeanwhile);
    }

    private IRenderedComponent<ProjectFormsPage> ShowForms() => Render<ProjectFormsPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<FormBuilderPage> ShowBuilder() =>
        Render<FormBuilderPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.FormId, BANNER));
}
