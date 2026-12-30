using Hasana.Application.Forms;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which Forms are named before a section, Custom field or Tag they use is removed, and what a Form remembers of a section that is gone.</summary>
public sealed class FormUseTests(PostgresContainer postgres) : FormTestsBase(postgres)
{
    private const int CHANNEL = 2;

    [Fact]
    public async Task Removing_a_section_field_or_tag_names_the_forms_of_the_project_that_use_it_open_or_not()
    {
        (long doing, long other) = (await AddSectionAsync("Doing"), await AddSectionAsync("Other"));
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        await Cast.Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = Cast.ProjectId, Name = "Urgent" }, Ct);
        long own = await Forms.OpenAsync(content => (content.Name, content.SectionId) = ("Own section", doing));
        long picks = await Forms.OpenAsync(content =>
        {
            content.Name = "Picks it";
            content.Questions.Add(ChannelQuestion(doing));
        });
        long fills = await Forms.OpenAsync(content =>
        {
            content.Name = "Fills it";
            FormQuestionForm question = FormCast.Question(FormQuestionKind.ShortText, "Anything else?");
            (question.Fills, question.CustomFieldId) = (FormAnswerPlace.CustomField, notes);
            content.Questions.Add(question);
        });
        long urgent = Assert.Single((await Forms.Of(Cast.Dina).GetFormAsync(own, Ct)).Places.Tags).Id;
        long tags = await Forms.OpenAsync(content =>
        {
            content.Name = "Tags it";
            FormQuestionForm question = FormCast.Choice((FormQuestionKind.SingleChoice, "How soon?"), "Now", "Later");
            question.Options = [question.Options[0] with { TagId = urgent }, question.Options[1]];
            content.Questions.Add(question);
        });
        await Forms.SetAudienceAsync(tags, FormAudience.Nobody);
        await Forms.Of(Cast.Dina).DeleteFormAsync(await Forms.OpenAsync(content => content.SectionId = doing), Ct);

        Assert.Equal([(own, "Own section"), (picks, "Picks it")], await UsersOfAsync(RuleThing.Section, doing));
        Assert.Equal([(fills, "Fills it")], await UsersOfAsync(RuleThing.Field, notes));
        Assert.Equal([(tags, "Tags it")], await UsersOfAsync(RuleThing.Tag, urgent));
        Assert.Empty(await UsersOfAsync(RuleThing.Section, other));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => FindAsync(Cast.Omar, (RuleThing.Section, doing)));
    }

    [Fact]
    public async Task A_form_and_an_option_remember_that_their_section_is_gone_until_another_choice_is_saved()
    {
        (long doing, long web) = (await AddSectionAsync("Doing"), await AddSectionAsync("Web"));
        long id = await Forms.OpenAsync(content =>
        {
            content.SectionId = doing;
            content.Questions.Add(ChannelQuestion(web));
        });
        Assert.Equal((false, false, false), await LostAsync(id));

        await RemoveSectionAsync(doing);
        await RemoveSectionAsync(web);
        Assert.Equal((true, true, false), await LostAsync(id));
        await Forms.ChangeAsync(id, content => content.AfterSending = "Thanks");
        Assert.Equal((true, true, false), await LostAsync(id));
        Assert.All((await Forms.ReadAsync(Cast.Omar, id)).Questions[CHANNEL].Options, option => Assert.False(option.HasLostSection));

        await Forms.ChangeAsync(id, content => content.PlaceIn(null));
        Assert.Equal((false, true, false), await LostAsync(id));
        await Cast.Mona.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = doing }, Ct);
        await Cast.Mona.Projects.RestoreSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = web }, Ct);

        Assert.Equal((false, false, false), await LostAsync(id));
        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(id, Ct);
        Assert.Equal((null, web), (form.SectionId, form.Questions[CHANNEL].Options[0].SectionId));
    }

    /// <summary>A question that picks the section, whose first option of two picks the one with <paramref name="sectionId" />.</summary>
    private static FormQuestionForm ChannelQuestion(long sectionId)
    {
        FormQuestionForm question = FormCast.Choice((FormQuestionKind.SingleChoice, "Which channel?"), "Web", "App");
        question.IsSectionPicker = true;
        question.Options = [question.Options[0] with { SectionId = sectionId }, question.Options[1]];
        return question;
    }

    private Task<long> AddSectionAsync(string name) => Cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = Cast.ProjectId, Name = name }, Ct);

    private Task RemoveSectionAsync(long sectionId) => Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = sectionId }, Ct);

    private Task<RulesAndFormsInUse> FindAsync(TestWorkspace.Member member, (RuleThing Thing, long Id) used) =>
        Cast.Workspace.Server.Api<IRuleUseService>(member.Browser).FindRulesAndFormsUsingAsync(RuleUseQuery.Of(used.Thing, used.Id).In(Cast.ProjectId), Ct);

    /// <summary>The Forms Mona is told of before she removes the thing.</summary>
    private async Task<IEnumerable<(long, string)>> UsersOfAsync(RuleThing thing, long id)
    {
        RulesAndFormsInUse uses = await FindAsync(Cast.Mona, (thing, id));
        Assert.Equal((uses.Forms.Count > 0, false), (uses.HasAny, uses.HasRules));
        return uses.Forms.Select(form => (form.Id, form.Name));
    }

    /// <summary>Whether the Form, and each option of the question asked third, lost its section.</summary>
    private async Task<(bool Form, bool First, bool Second)> LostAsync(long formId)
    {
        FormBuilderView form = await Forms.Of(Cast.Dina).GetFormAsync(formId, Ct);
        IReadOnlyList<FormOptionView> options = form.Questions[CHANNEL].Options;
        return (form.HasLostSection, options[0].HasLostSection, options[1].HasLostSection);
    }
}
