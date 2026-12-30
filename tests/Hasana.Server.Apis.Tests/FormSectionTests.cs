using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Domain.Forms;

namespace Hasana.Server.Apis.Tests;

/// <summary>The section a Form puts its tasks in: its own, or the one an answer picks.</summary>
public sealed class FormSectionTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private const int CHANNEL = 2;

    [Fact]
    public async Task The_task_goes_in_the_forms_section_or_none()
    {
        long doing = await AddSectionAsync("Doing");
        long id = await Forms.OpenAsync();
        Assert.Null(await SectionOfAsync(await SendAsync(id)));

        await Forms.ChangeAsync(id, content => content.SectionId = doing);

        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal(doing, form.SectionId);
        Assert.Equal([(doing, "Doing")], form.Places.Sections.Select(section => (section.Id, section.Name)));
        Assert.Equal("Doing", await SectionOfAsync(await SendAsync(id)));
    }

    [Fact]
    public async Task The_option_picked_says_the_section_and_one_without_a_section_or_no_answer_uses_the_forms_own()
    {
        (long web, long inbox) = (await AddSectionAsync("Web"), await AddSectionAsync("Inbox"));
        long id = await Forms.OpenAsync(content =>
        {
            content.SectionId = inbox;
            content.Questions.Add(ChannelQuestion(web, null));
        });

        Assert.Equal(("Web", "Inbox", "Inbox"), (await SectionOfAsync(await SendAsync(id, 0)), await SectionOfAsync(await SendAsync(id, 1)), await SectionOfAsync(await SendAsync(id))));

        await Forms.ChangeAsync(id, content => content.SectionId = null);
        Assert.Equal(("Web", null), (await SectionOfAsync(await SendAsync(id, 0)), await SectionOfAsync(await SendAsync(id, 1))));
    }

    [Fact]
    public async Task A_yes_or_no_question_can_pick_the_section_and_a_hidden_one_picks_none()
    {
        (long rush, long calm) = (await AddSectionAsync("Rush"), await AddSectionAsync("Calm"));
        long id = await Forms.OpenAsync(content =>
        {
            FormQuestionForm channel = FormCast.Choice((FormQuestionKind.SingleChoice, "Which channel?"), "Web", "App");
            FormQuestionForm urgent = FormCast.ShownFor(FormCast.Question(FormQuestionKind.YesNo, "Is it urgent?"), (channel, [0]));
            urgent.IsSectionPicker = true;
            urgent.Options = urgent.Options.Select(option => option with { SectionId = option.IsYes == true ? rush : calm }).ToList();
            content.Questions.AddRange([channel, urgent]);
        });

        Assert.Equal(("Rush", null), (await SectionOfAsync(await SendUrgentAsync(0)), await SectionOfAsync(await SendUrgentAsync(1))));

        Task<long> SendUrgentAsync(int channel) => Forms.SendAsync((Cast.Omar, id, "A banner"), filling =>
        {
            FormCast.Pick(filling.Answers[CHANNEL], channel);
            FormCast.Pick(filling.Answers[CHANNEL + 1], filling.Answers[CHANNEL + 1].Question.Options.ToList().FindIndex(option => option.IsYes == true));
        });
    }

    [Fact]
    public async Task A_deleted_section_leaves_its_option_to_the_forms_own_and_the_form_to_none()
    {
        (long web, long inbox) = (await AddSectionAsync("Web"), await AddSectionAsync("Inbox"));
        long id = await Forms.OpenAsync(content =>
        {
            content.SectionId = inbox;
            content.Questions.Add(ChannelQuestion(web, null));
        });
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, id, "On its way"), filling => FormCast.Pick(filling.Answers[CHANNEL], 0));

        await RemoveSectionAsync(web);

        Assert.Equal("Inbox", await SectionOfAsync((await Forms.Of(Cast.Omar).SendAsync(sent, Ct)).TaskId));
        await RemoveSectionAsync(inbox);
        Assert.Null(await SectionOfAsync(await SendAsync(id, 0)));
        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Null(form.SectionId);
        Assert.All(form.Questions[CHANNEL].Options, option => Assert.Null(option.SectionId));
        Assert.True(form.Questions[CHANNEL].IsSectionPicker);
    }

    [Fact]
    public async Task A_section_put_back_takes_the_tasks_of_its_form_and_option_again_unless_they_name_another_since()
    {
        (long web, long inbox) = (await AddSectionAsync("Web"), await AddSectionAsync("Inbox"));
        long id = await Forms.OpenAsync(content =>
        {
            content.SectionId = web;
            content.Questions.Add(ChannelQuestion(web, null));
        });
        long changed = await Forms.OpenAsync(content => content.SectionId = web);

        await RemoveSectionAsync(web);
        await Forms.ChangeAsync(changed, content => content.SectionId = inbox);
        await Cast.Mona.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = web }, Ct);

        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal(web, form.SectionId);
        Assert.Equal([web, null], form.Questions[CHANNEL].Options.Select(option => option.SectionId));
        Assert.Equal(inbox, (await Forms.Of(Cast.Dina).GetFormAsync(changed, Ct)).SectionId);
    }

    [Fact]
    public async Task A_section_of_another_project_or_one_deleted_before_the_save_is_refused()
    {
        long elsewhere = await Cast.Mona.CreateProjectAsync("Rebrand", Cast.ArtId);
        long foreign = await Cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = elsewhere, Name = "Ideas" }, Ct);
        long web = await AddSectionAsync("Web");
        long id = await Forms.OpenAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Forms.ChangeAsync(id, content => content.SectionId = foreign));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Forms.ChangeAsync(id, content => content.Questions.Add(ChannelQuestion(web, foreign))));
        await RemoveSectionAsync(web);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => Forms.ChangeAsync(id, content => content.SectionId = web));
    }

    [Fact]
    public async Task Only_one_single_choice_or_yes_or_no_question_can_pick_the_section()
    {
        long web = await AddSectionAsync("Web");
        long id = await Forms.OpenAsync();

        await AssertInvalidAsync(ChannelQuestion(web, null), ChannelQuestion(null, web));
        foreach (FormQuestionKind kind in Enum.GetValues<FormQuestionKind>().Except([FormQuestionKind.SingleChoice, FormQuestionKind.YesNo]))
        {
            FormQuestionForm question = FormCast.Choice((kind, "Which channel?"), kind == FormQuestionKind.MultipleChoice ? ["Web", "App"] : []);
            question.IsSectionPicker = true;
            await AssertInvalidAsync(question);
        }

        Task AssertInvalidAsync(params FormQuestionForm[] questions) =>
            TestWorkspace.AssertRefusedAsync(Refusal.InvalidFormQuestions, () => Forms.ChangeAsync(id, content => content.Questions.AddRange(questions)));
    }

    [Fact]
    public async Task A_question_that_no_longer_picks_the_section_forgets_the_sections_of_its_options()
    {
        long web = await AddSectionAsync("Web");
        long id = await Forms.OpenAsync(content => content.Questions.Add(ChannelQuestion(web, null)));

        await Forms.ChangeAsync(id, content => content.PickSectionBy(null));

        FormQuestionView question = (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).Questions[CHANNEL];
        Assert.False(question.IsSectionPicker);
        Assert.All(question.Options, option => Assert.Null(option.SectionId));
        Assert.Null(await SectionOfAsync(await SendAsync(id, 0)));
    }

    [Fact]
    public async Task A_sender_learns_of_no_section_the_answers_pick()
    {
        long web = await AddSectionAsync("Web");
        long id = await Forms.OpenAsync(content => content.Questions.Add(ChannelQuestion(web, null)));

        FormQuestionView question = (await Forms.ReadAsync(Cast.Omar, id)).Questions[CHANNEL];

        Assert.False(question.IsSectionPicker);
        Assert.All(question.Options, option => Assert.Null(option.SectionId));
    }

    [Fact]
    public async Task A_section_deleted_while_answers_are_on_their_way_loses_none()
    {
        long web = await AddSectionAsync("Web");
        long id = await Forms.OpenAsync(content => content.SectionId = web);
        FormSubmission sent = await Forms.AnswerAsync((Cast.Omar, id, "A banner"));
        long task = 0;

        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE",
            async () => task = (await Forms.Of(Cast.Omar).SendAsync(sent, Ct)).TaskId, () => RemoveSectionAsync(web));

        Assert.Null(await SectionOfAsync(task));
    }

    /// <summary>A question that picks the section, whose options Web and App pick the ones given.</summary>
    private static FormQuestionForm ChannelQuestion(long? webSection, long? appSection)
    {
        FormQuestionForm question = FormCast.Choice((FormQuestionKind.SingleChoice, "Which channel?"), "Web", "App");
        question.IsSectionPicker = true;
        question.Options = [question.Options[0] with { SectionId = webSection }, question.Options[1] with { SectionId = appSection }];
        return question;
    }

    private Task<long> AddSectionAsync(string name) => Cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = Cast.ProjectId, Name = name }, Ct);

    private Task RemoveSectionAsync(long sectionId) => Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = sectionId }, Ct);

    /// <summary>Sends the Form, with the options at <paramref name="channels" /> of the question asked third picked.</summary>
    private Task<long> SendAsync(long formId, params int[] channels) => Forms.SendAsync((Cast.Omar, formId, "A banner"), filling =>
    {
        if (channels.Length > 0)
            FormCast.Pick(filling.Answers[CHANNEL], channels);
    });

    private async Task<string?> SectionOfAsync(long taskId) => Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Homes).SectionName;
}
