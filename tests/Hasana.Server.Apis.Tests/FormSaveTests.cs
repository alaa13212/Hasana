using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Forms;

namespace Hasana.Server.Apis.Tests;

/// <summary>Who saved a Form last, saves that meet, the pace of a Form, and its Preview.</summary>
public sealed class FormSaveTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    [Fact]
    public async Task A_form_says_who_made_it_and_then_who_saved_it_last_and_opening_it_counts_for_nothing()
    {
        long id = await Forms.OpenAsync();
        FormBuilderView made = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal((1, "Dina Saleh"), (made.Saves, made.LastSave!.Name));

        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        FormContentForm content = FormContentForm.From(made);
        content.Name = "Poster request";
        SavedForm saved = await Forms.Of(Cast.Sami).SaveFormAsync(content, Ct);
        await Forms.SetAudienceAsync(id, FormAudience.Nobody);

        FormBuilderView changed = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal((2, 2, TimeSpan.FromMinutes(5)), (saved.Saves, changed.Saves, changed.LastSave!.At - made.LastSave!.At));
        Assert.NotEqual(made.LastSave.Name, changed.LastSave.Name);
    }

    [Fact]
    public async Task A_change_of_an_earlier_save_is_refused_until_it_names_the_last_one()
    {
        long id = await Forms.OpenAsync();
        FormContentForm mine = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(id, Ct));
        FormContentForm theirs = FormContentForm.From(await Forms.Of(Cast.Sami).GetFormAsync(id, Ct));
        theirs.Questions.RemoveAt(1);
        theirs.Questions.Add(FormCast.Question(FormQuestionKind.ShortText, "Theirs"));
        await Forms.Of(Cast.Sami).SaveFormAsync(theirs, Ct);
        mine.Questions.Add(FormCast.Question(FormQuestionKind.ShortText, "Mine"));

        await TestWorkspace.AssertRefusedAsync(Refusal.FormSavedMeanwhile, () => Forms.Of(Cast.Dina).SaveFormAsync(mine, Ct));
        mine.Saves = 2;
        Assert.Equal(3, (await Forms.Of(Cast.Dina).SaveFormAsync(mine, Ct)).Saves);

        Assert.Equal(["What do you need?", "When do you need it?", "Mine"], (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).Questions.Select(question => question.Label));
    }

    [Fact]
    public async Task Of_two_saves_that_meet_one_is_refused()
    {
        long id = await Forms.OpenAsync();
        FormContentForm mine = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(id, Ct));
        FormContentForm theirs = FormContentForm.From(await Forms.Of(Cast.Sami).GetFormAsync(id, Ct));
        (mine.Name, theirs.Name) = ("Mine", "Theirs");
        List<Refusal?> outcomes = [];

        await Cast.Workspace.WhileHeldAsync($"SELECT 1 FROM projects WHERE id = {Cast.ProjectId} FOR UPDATE",
            async () => outcomes.Add(await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Dina).SaveFormAsync(mine, Ct))),
            async () => outcomes.Add(await TestWorkspace.OutcomeAsync(() => Forms.Of(Cast.Sami).SaveFormAsync(theirs, Ct))));

        Assert.Equal([null, Refusal.FormSavedMeanwhile], outcomes.Order());
    }

    [Fact]
    public async Task The_pace_reaches_whoever_fills_the_form_in()
    {
        long id = await Forms.OpenAsync();
        Assert.Equal(FormPace.OnePage, (await Forms.ReadAsync(Cast.Omar, id)).Pace);

        await Forms.ChangeAsync(id, content => content.Pace = FormPace.OneQuestionAtATime);

        Assert.Equal(FormPace.OneQuestionAtATime, (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).Pace);
        Assert.Equal(FormPace.OneQuestionAtATime, (await Forms.ReadAsync(Cast.Omar, id)).Pace);
    }

    [Fact]
    public async Task A_preview_shows_the_unsaved_form_and_saves_nothing()
    {
        long id = await Forms.OpenAsync();
        FormContentForm content = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(id, Ct));
        FormQuestionForm channel = FormCast.Choice((FormQuestionKind.SingleChoice, "Which channel?"), "Web", "Print");
        content.Introduction = "Ask **early**.";
        content.Pace = FormPace.OneQuestionAtATime;
        content.Questions.AddRange([channel, FormCast.ShownFor(FormCast.Question(FormQuestionKind.Number, "How many copies?"), (channel, [1]))]);

        OpenFormView preview = await Forms.Of(Cast.Dina).PreviewFormAsync(content, Ct);

        FormFilling filling = new(preview, DateOnly.MinValue);
        Assert.Equal(("Banner request", FormPace.OneQuestionAtATime), (preview.Name, preview.Pace));
        Assert.Contains("<strong>early</strong>", preview.IntroductionHtml);
        Assert.False(filling.Answers[3].IsShown);
        FormCast.Pick(filling.Answers[2], 1);
        Assert.True(filling.Answers[3].IsShown);
        Assert.Equal((2, 1), ((await Forms.ReadAsync(Cast.Omar, id)).Questions.Count, (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct)).Saves));
    }

    [Fact]
    public async Task A_form_that_could_not_be_saved_has_no_preview()
    {
        FormContentForm content = FormContentForm.From(await Forms.Of(Cast.Dina).GetFormAsync(await Forms.OpenAsync(), Ct));
        content.Questions.Add(FormCast.Question(FormQuestionKind.ShortText, " "));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingQuestionLabel, () => Forms.Of(Cast.Dina).PreviewFormAsync(content, Ct));
        content.Questions.Clear();
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFormQuestions, () => Forms.Of(Cast.Dina).PreviewFormAsync(content, Ct));
    }
}
