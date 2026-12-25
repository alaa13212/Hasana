using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Copies of a Form in its own project and in others.</summary>
public sealed class FormCopyTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    [Fact]
    public async Task A_duplicate_asks_and_fills_the_same_but_is_closed_with_a_link_of_its_own()
    {
        await AddPlacesAsync(Cast.ProjectId, "Web", "Print");
        long film = await Cast.Workspace.CreateTeamAsync("Film", Cast.StudioId);
        FormTaskPlaces places = await PlacesAsync(Cast.ProjectId);
        long id = await Forms.OpenAsync(content =>
        {
            FillPlaces(content, places);
            content.Introduction = "Ask **early**.";
            content.Pace = FormPace.OneQuestionAtATime;
            content.Target = new FormTarget(film);
        });

        long copyId = await CopyAsync(Cast.Dina, (id, Cast.ProjectId));

        (FormBuilderView original, FormBuilderView copy) = (await Forms.Of(Cast.Dina).GetFormAsync(id, Ct), await Forms.Of(Cast.Dina).GetFormAsync(copyId, Ct));
        Assert.Equal(("Copy", false, false, 1), (copy.Name, copy.IsOpen, copy.IsOffered, copy.Saves));
        Assert.NotEqual(original.LinkKey, copy.LinkKey);
        Assert.Equal((original.Introduction, original.Pace, original.Target, original.SectionId), (copy.Introduction, copy.Pace, copy.Target, copy.SectionId));
        Assert.Equal(original.Questions.Select(Linked), copy.Questions.Select(Linked));
        Assert.Empty(original.Questions.Select(question => question.Id).Intersect(copy.Questions.Select(question => question.Id)));
        Assert.Equal([copy.Questions[2].Options[1].Id], copy.Questions[3].ShownFor);
    }

    [Fact]
    public async Task A_copy_in_another_project_fills_what_has_the_same_name_there_and_lets_go_of_the_rest()
    {
        await AddPlacesAsync(Cast.ProjectId, "Web", "Print");
        FormTaskPlaces own = await PlacesAsync(Cast.ProjectId);
        long like = await Cast.Mona.CreateProjectAsync("Like it", Cast.ArtId);
        await AddPlacesAsync(like, "PRINT", "Radio");
        long bare = await Cast.Mona.CreateProjectAsync("Bare", Cast.ArtId);
        long id = await Forms.OpenAsync(content => FillPlaces(content, own));

        FormBuilderView alike = await Forms.Of(Cast.Dina).GetFormAsync(await CopyAsync(Cast.Dina, (id, like)), Ct);
        FormBuilderView lost = await Forms.Of(Cast.Dina).GetFormAsync(await CopyAsync(Cast.Dina, (id, bare)), Ct);

        FormTaskPlaces theirs = await PlacesAsync(like);
        Assert.Equal((like, Section(theirs, "Doing")), (alike.Project.Id, alike.SectionId));
        Assert.Equal(theirs.Fields.Single().Id, alike.Questions[2].CustomFieldId);
        Assert.Equal(["PRINT", "Radio"], alike.Questions[2].Options.Select(option => option.Name));
        Assert.Equal([alike.Questions[2].Options[0].Id], alike.Questions[3].ShownFor);
        Assert.Equal(theirs.Tags.Single().Id, alike.Questions[4].Options[0].TagId);

        Assert.Null(lost.SectionId);
        Assert.Equal((FormAnswerPlace.Unlinked, null), (lost.Questions[2].Fills, lost.Questions[2].CustomFieldId));
        Assert.Equal(["Web", "Print"], lost.Questions[2].Options.Select(option => option.Name));
        Assert.Equal([lost.Questions[2].Options[1].Id], lost.Questions[3].ShownFor);
        Assert.All(lost.Questions[4].Options, option => Assert.Null(option.TagId));
        Assert.DoesNotContain(lost.Questions, question => question.IsSectionPicker);
    }

    [Fact]
    public async Task Tasks_of_a_copy_go_to_the_team_that_owns_its_project_as_those_of_the_original_do()
    {
        long film = await Cast.Workspace.CreateTeamAsync("Film", Cast.StudioId);
        long reel = await Cast.Lina.CreateProjectAsync("Reel", film);
        long own = await Forms.OpenAsync();
        long toFilm = await Forms.OpenAsync(content => content.Target = new FormTarget(film));

        Assert.Equal(FormTarget.OWN_INTAKE, (await Forms.Of(Cast.Lina).GetFormAsync(await CopyAsync(Cast.Lina, (own, reel)), Ct)).Target);
        Assert.Equal(FormTarget.OWN_INTAKE, (await Forms.Of(Cast.Lina).GetFormAsync(await CopyAsync(Cast.Lina, (toFilm, reel)), Ct)).Target);
    }

    [Fact]
    public async Task Only_whoever_may_change_forms_in_both_projects_copies_one()
    {
        long id = await Forms.OpenAsync();
        long film = await Cast.Workspace.CreateTeamAsync("Film", Cast.StudioId);
        TestWorkspace.Member filmLead = await Cast.Workspace.AddPersonToAsync("Huda Karim", (film, TeamRole.Lead));
        long reel = await filmLead.CreateProjectAsync("Reel", film);

        await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => CopyAsync(Cast.Mona, (id, Cast.ProjectId)));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => CopyAsync(Cast.Dina, (id, reel)));
        await TestWorkspace.AssertRefusedAsync(Refusal.FormChangeNotAllowed, () => CopyAsync(filmLead, (id, reel)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => CopyAsync(Cast.Dina, (id, TestWorkspace.UNKNOWN_ID)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownForm, () => CopyAsync(Cast.Dina, (TestWorkspace.UNKNOWN_ID, Cast.ProjectId)));
    }

    [Fact]
    public async Task A_copy_over_the_limit_of_forms_is_refused()
    {
        long id = await Forms.OpenAsync();
        for (int made = 1; made < Form.MAX_PER_PROJECT; made++)
            await CopyAsync(Cast.Dina, (id, Cast.ProjectId));

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyForms, () => CopyAsync(Cast.Dina, (id, Cast.ProjectId)));
        Assert.Equal(Form.MAX_PER_PROJECT, (await Forms.Of(Cast.Dina).GetFormsAsync(Cast.ProjectId, Ct)).Forms.Count);
    }

    private Task<long> CopyAsync(TestWorkspace.Member caller, (long FormId, long ProjectId) copied) => Forms.Of(caller).CopyFormAsync(new CopyFormForm { FormId = copied.FormId, ProjectId = copied.ProjectId, Name = " Copy " }, Ct);

    /// <summary>Gives a project a section, a Tag and a Dropdown with <paramref name="options" />.</summary>
    private async Task AddPlacesAsync(long projectId, params string[] options)
    {
        await Cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = projectId, Name = "Doing" }, Ct);
        await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = projectId, Name = "Channel", Kind = CustomFieldKind.Dropdown, OptionNames = [.. options] }, Ct);
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = projectId, Name = "Rush" }, Ct);
    }

    /// <summary>What a project has for answers to fill, read through a Form made there.</summary>
    private async Task<FormTaskPlaces> PlacesAsync(long projectId) => (await Forms.Of(Cast.Dina).GetFormAsync(await Forms.OpenAsync(projectId: projectId), Ct)).Places;

    /// <summary>Has a Form ask for the Dropdown, one question more for its second option, and a choice that adds the Tag and picks the section.</summary>
    private static void FillPlaces(FormContentForm content, FormTaskPlaces places)
    {
        FormQuestionForm channel = FormQuestionForm.For(places.Fields.Single());
        FormQuestionForm rush = FormCast.Choice((FormQuestionKind.SingleChoice, "In a hurry?"), "Yes", "No");
        rush.Options = [rush.Options[0] with { TagId = places.Tags.Single().Id, SectionId = Section(places, "Doing") }, rush.Options[1]];
        rush.IsSectionPicker = true;
        content.SectionId = Section(places, "Doing");
        content.Questions.AddRange([channel, FormCast.ShownFor(FormCast.Question(FormQuestionKind.Number, "How many copies?"), (channel, [1])), rush]);
    }

    private static long Section(FormTaskPlaces places, string name) => places.Sections.Single(section => section.Name == name).Id;

    private static (string, FormAnswerPlace, long?, bool, string) Linked(FormQuestionView question) => (question.Label, question.Fills, question.CustomFieldId, question.IsSectionPicker,
        string.Join('|', question.Options.Select(option => $"{option.Name} {option.FieldOptionId} {option.TagId} {option.SectionId}")));
}
