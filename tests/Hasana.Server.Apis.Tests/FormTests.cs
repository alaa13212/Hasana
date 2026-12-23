using System.Globalization;
using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Localisation;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>Making, changing, opening and closing a project's Forms.</summary>
public sealed class FormTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private FormCast _forms = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _forms = new FormCast(_cast);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_new_form_starts_closed_asking_what_is_needed_and_when()
    {
        long id = await CreateAsync(_cast.Dina, "  Banner request ");

        FormBuilderView form = await _forms.Of(_cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal(("Banner request", false, "Art", true), (form.Name, form.IsOpen, form.Project.TeamName, form.Project.IsTakingAnswers));
        Assert.Equal(
            [
                ("What do you need?", FormQuestionKind.ShortText, FormAnswerPlace.Name, true),
                ("When do you need it?", FormQuestionKind.Date, FormAnswerPlace.RequestedDate, false),
            ],
            form.Questions.Select(question => (question.Label, question.Kind, question.Fills, question.IsRequired)));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormClosed, () => _forms.Of(_cast.Mona).GetOpenFormAsync(id, Ct));
    }

    [Fact]
    public async Task A_form_made_in_Arabic_starts_with_the_Arabic_questions_and_offers_the_date_question_in_the_same_words()
    {
        IFormService forms = _cast.Workspace.Server.Api<IFormService>(_cast.Dina.Browser, new PageLanguageHandler());
        CultureInfo shown = CultureInfo.CurrentUICulture;
        FormBuilderView form;
        try
        {
            CultureInfo.CurrentUICulture = Language.ARABIC.CreateCulture();
            form = await forms.GetFormAsync(await forms.CreateFormAsync(new NewFormForm { ProjectId = _cast.ProjectId, Name = "طلب لافتة" }, Ct), Ct);
        }
        finally
        {
            CultureInfo.CurrentUICulture = shown;
        }

        Assert.Equal(["ماذا تحتاج؟", "متى تحتاجه؟"], form.Questions.Select(question => question.Label));
        Assert.Equal(form.Questions[1].Label, form.RequestedDateQuestion);
    }

    [Fact]
    public async Task Leads_and_Dispatchers_of_the_team_and_of_teams_above_change_forms_and_nobody_else_does()
    {
        TestWorkspace.Member aboveDispatcher = await _cast.Workspace.AddPersonToAsync("Rana Aziz", (_cast.StudioId, TeamRole.Dispatcher));
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Gus Guest", (_cast.ArtId, TeamRole.Guest));
        long sibling = await _cast.Workspace.CreateTeamAsync("Film", _cast.StudioId);
        TestWorkspace.Member otherLead = await _cast.Workspace.AddPersonToAsync("Huda Karim", (sibling, TeamRole.Lead));
        long id = await _forms.OpenAsync();
        FormContentForm content = FormContentForm.From(await _forms.Of(_cast.Dina).GetFormAsync(id, Ct));

        foreach (TestWorkspace.Member editor in new[] { _cast.Sami, _cast.Dina, _cast.Lina, aboveDispatcher })
        {
            await CreateAsync(editor, $"By {editor.Id}");
            await _forms.Of(editor).GetFormAsync(id, Ct);
            Assert.Equal(content.Questions.Select(question => question.Id!.Value), await _forms.Of(editor).SaveFormAsync(content, Ct));
            await _forms.Of(editor).SetOpenAsync(new FormOpenForm { FormId = id, IsOpen = true }, Ct);
            Assert.True((await _forms.Of(editor).GetFormsAsync(_cast.ProjectId, Ct)).CanChange);
        }

        foreach (TestWorkspace.Member other in new[] { _cast.Mona, _cast.Omar, guest, otherLead })
        {
            IFormService forms = _forms.Of(other);
            await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => CreateAsync(other, "Mine"));
            await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => forms.GetFormAsync(id, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => forms.SaveFormAsync(content, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => forms.SetOpenAsync(new FormOpenForm { FormId = id }, Ct));
            Assert.False((await forms.GetFormsAsync(_cast.ProjectId, Ct)).CanChange);
        }
    }

    [Fact]
    public async Task An_agent_makes_changes_opens_and_closes_no_form_even_for_a_lead()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        long team = await workspace.CreateTeamAsync("Print");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Huda Karim", (team, TeamRole.Lead));
        long project = await lead.CreateProjectAsync("Posters", team);
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        IFormService forms = workspace.Server.Api<IFormService>(lead.Browser);
        long form = await forms.CreateFormAsync(new NewFormForm { ProjectId = project, Name = "Poster" }, Ct);

        await AssertRefusedAsync(agent, ("test_make_form", new Dictionary<string, object?> { ["projectId"] = project, ["name"] = "Banner" }));
        await AssertRefusedAsync(agent, ("test_change_form", new Dictionary<string, object?> { ["formId"] = form, ["name"] = "Banner" }));
        await AssertRefusedAsync(agent, ("test_set_form_open", new Dictionary<string, object?> { ["formId"] = form, ["isOpen"] = true }));
        await forms.SetOpenAsync(new FormOpenForm { FormId = form, IsOpen = true }, Ct);
        await AssertRefusedAsync(agent, ("test_set_form_open", new Dictionary<string, object?> { ["formId"] = form, ["isOpen"] = false }));

        Assert.Equal([("Poster", true)], (await forms.GetFormsAsync(project, Ct)).Forms.Select(item => (item.Name, item.IsOpen)));
    }

    [Fact]
    public async Task Whoever_only_reads_the_project_sees_its_open_forms_alone()
    {
        long closed = await CreateAsync(_cast.Dina, "Video request");
        long open = await _forms.OpenAsync();

        Assert.Equal([(closed, false), (open, true)], (await _forms.Of(_cast.Dina).GetFormsAsync(_cast.ProjectId, Ct)).Forms.Select(form => (form.Id, form.IsOpen)));
        Assert.Equal([(open, true)], (await _forms.Of(_cast.Mona).GetFormsAsync(_cast.ProjectId, Ct)).Forms.Select(form => (form.Id, form.IsOpen)));
    }

    [Fact]
    public async Task A_private_projects_forms_are_unknown_to_whoever_may_not_read_it()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long id = await _forms.OpenAsync(projectId: hidden);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _forms.Of(_cast.Omar).GetFormsAsync(hidden, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => _forms.Of(_cast.Omar).GetFormAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => _forms.Of(_cast.Dina).GetFormAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task Saving_replaces_the_texts_and_questions_in_their_order()
    {
        long id = await CreateAsync(_cast.Dina, "Banner request");
        long kept = (await _forms.Of(_cast.Dina).GetFormAsync(id, Ct)).Questions[0].Id;

        await _forms.ChangeAsync(id, content =>
        {
            content.Name = "Banners";
            content.Introduction = "Tell us **everything**.";
            content.AfterSending = "Thank you.\nWe answer on Sunday.";
            content.Questions[0].Label = "Which banner?";
            content.Questions[0].HelpText = "A few words";
            content.Questions.RemoveAt(1);
            content.Questions.Insert(0, FormCast.Question(FormQuestionKind.Heading, "The banner"));
            content.Questions.Add(FormCast.RequiredQuestion(FormQuestionKind.Number, "How wide?"));
        });

        FormBuilderView form = await _forms.Of(_cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal(("Banners", "Tell us **everything**.", "Thank you.\nWe answer on Sunday."), (form.Name, form.Introduction, form.AfterSending));
        Assert.Equal(["The banner", "Which banner?", "How wide?"], form.Questions.Select(question => question.Label));
        Assert.Equal((kept, "A few words"), (form.Questions[1].Id, form.Questions[1].HelpText));
    }

    [Fact]
    public async Task A_form_that_lost_its_name_question_or_misuses_one_is_refused()
    {
        long id = await CreateAsync(_cast.Dina, "Banner request");

        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions.RemoveAt(0));
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[0].IsRequired = false);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[0].Kind = FormQuestionKind.LongText);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions[1].Kind = FormQuestionKind.Number);
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions.Add(new FormQuestionForm { Kind = FormQuestionKind.Date, Fills = FormAnswerPlace.RequestedDate, Label = "Again?" }));
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions.Add(FormCast.RequiredQuestion(FormQuestionKind.Heading, "Sizes")));
        await RefusedAsync(Refusal.InvalidFormQuestions, content => content.Questions.Add(FormCast.Question((FormQuestionKind)99, "Odd")));
        await RefusedAsync(Refusal.MissingQuestionLabel, content => content.Questions[1].Label = " ");
        await RefusedAsync(Refusal.MissingFormName, content => content.Name = "");
        await RefusedAsync(Refusal.FormIntroductionTooLong, content => content.Introduction = new string('a', Form.MAX_INTRODUCTION_LENGTH + 1));
        await RefusedAsync(Refusal.AfterSendingTooLong, content => content.AfterSending = new string('a', Form.MAX_AFTER_SENDING_LENGTH + 1));
        await RefusedAsync(Refusal.QuestionHelpTooLong, content => content.Questions[0].HelpText = new string('a', FormQuestion.MAX_HELP_LENGTH + 1));

        Task RefusedAsync(Refusal expected, Action<FormContentForm> change) => TestWorkspace.AssertRefusedAsync(expected, () => _forms.ChangeAsync(id, change));
    }

    [Fact]
    public async Task A_project_has_twenty_forms_at_most_and_a_form_a_hundred_questions()
    {
        long id = 0;
        for (int number = 1; number <= 20; number++)
            id = await CreateAsync(_cast.Dina, $"Form {number}");

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyForms, () => CreateAsync(_cast.Dina, "Form 21"));

        await _forms.ChangeAsync(id, content => content.Questions.AddRange(Enumerable.Range(3, 98).Select(number => FormCast.Question(FormQuestionKind.ShortText, $"Question {number}"))));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyFormQuestions, () => _forms.ChangeAsync(id, content => content.Questions.Add(FormCast.Question(FormQuestionKind.ShortText, "Question 101"))));
        Assert.Equal(100, (await _forms.Of(_cast.Dina).GetFormAsync(id, Ct)).Questions.Count);
    }

    [Fact]
    public async Task Two_people_making_the_last_form_at_once_make_one()
    {
        for (int number = 1; number <= 19; number++)
            await CreateAsync(_cast.Dina, $"Form {number}");

        List<Refusal?> outcomes = new();
        await _cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR UPDATE", MakeAsync(_cast.Dina), MakeAsync(_cast.Sami));

        Assert.Equal([null, Refusal.TooManyForms], outcomes.Order());

        Func<Task> MakeAsync(TestWorkspace.Member member) => async () =>
        {
            Refusal? outcome = await TestWorkspace.OutcomeAsync(() => CreateAsync(member, "The last"));
            lock (outcomes)
                outcomes.Add(outcome);
        };
    }

    [Fact]
    public async Task Project_activity_records_a_form_made_changed_opened_and_closed_with_one_line_a_save()
    {
        long id = await CreateAsync(_cast.Dina, "Banner request");
        await _forms.ChangeAsync(id, _ => { });
        await _forms.ChangeAsync(id, content =>
        {
            content.Name = "Banners";
            content.Questions.RemoveAt(1);
            content.Questions.Add(FormCast.Question(FormQuestionKind.Number, "How wide?"));
        });
        await _forms.Of(_cast.Sami).SetOpenAsync(new FormOpenForm { FormId = id, IsOpen = true }, Ct);
        await _forms.Of(_cast.Sami).SetOpenAsync(new FormOpenForm { FormId = id, IsOpen = true }, Ct);
        await _forms.Of(_cast.Sami).SetOpenAsync(new FormOpenForm { FormId = id }, Ct);

        IReadOnlyList<ProjectActivityView> activity = await _cast.Workspace.Server.Api<IProjectOverviewService>(_cast.Mona.Browser).GetActivityAsync(_cast.ProjectId, Ct);
        Assert.Equal(
            [
                (ProjectActivityKind.FormClosed, "Banners", "Sami Nasser"),
                (ProjectActivityKind.FormOpened, "Banners", "Sami Nasser"),
                (ProjectActivityKind.FormChanged, "Banners", "Dina Saleh"),
                (ProjectActivityKind.FormMade, "Banner request", "Dina Saleh"),
            ],
            activity.Select(entry => (entry.Kind, entry.ToLabelOrName, entry.Actor.Name)));
    }

    private static async Task AssertRefusedAsync(McpClient agent, (string Tool, Dictionary<string, object?> Arguments) call)
    {
        CallToolResult refused = await agent.CallToolAsync(call.Tool, call.Arguments, cancellationToken: Ct);
        Assert.Equal("Refused: FormChangeNotAllowed.", string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text)));
    }

    private Task<long> CreateAsync(TestWorkspace.Member member, string name) => _forms.Of(member).CreateFormAsync(new NewFormForm { ProjectId = _cast.ProjectId, Name = name }, Ct);
}
