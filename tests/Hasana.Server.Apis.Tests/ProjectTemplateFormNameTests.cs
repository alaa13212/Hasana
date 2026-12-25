using Hasana.Application.Filtering;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Application.Views;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Domain.Views;

namespace Hasana.Server.Apis.Tests;

/// <summary>Rules and views that name a Form of the project template or project they come with.</summary>
public sealed class ProjectTemplateFormNameTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task What_a_template_names_its_own_form_by_becomes_the_form_of_each_project_made_from_it()
    {
        long part = await Parts(Cast.Mona).CreateFormAsync(new NewTemplateFormForm { TemplateId = Template.Id, Name = "Requests" }, Ct);
        long named = Assert.Single((await Parts(Cast.Mona).GetRuleChoicesAsync(Template.Id, null, Ct)).Forms).Id;
        RuleForm rule = RuleOf(("Thank", ChosenForm(named)), RuleCast.Say("Thanks"));
        rule.Conditions = FormCast.Where(FilterOperator.Is, named);
        await Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = rule }, Ct);
        Assert.Empty(Assert.Single((await Parts(Cast.Mona).GetRulesAsync(Template.Id, Ct)).Rules).Faults);

        ProjectFromTemplate first = await UseAsync();
        ProjectFromTemplate second = await UseAsync();

        Assert.NotEqual(part, named);
        Assert.True(first.IsWhole);
        long own = await OnlyFormOfAsync(first.ProjectId);
        Assert.NotEqual(own, await OnlyFormOfAsync(second.ProjectId));
        await AssertNamesAsync(first.ProjectId, own);
        await AssertNamesAsync(second.ProjectId, await OnlyFormOfAsync(second.ProjectId));
        await Forms.SetAudienceAsync(own, FormAudience.Organisation);
        await Forms.SendAsync((Cast.Omar, own, "Banner"));
        await Rules.RunAsync();
        Assert.NotNull(Assert.Single(await RulesOfAsync(first.ProjectId)).Recent);
    }

    [Fact]
    public async Task A_saved_projects_rules_and_views_name_its_form_in_the_template_and_in_the_projects_made_from_it()
    {
        long form = await Forms.OpenAsync();
        RuleForm rule = RuleOf(("Thank", ChosenForm(form)), RuleCast.Say("Thanks"));
        (rule.Holder, rule.Conditions) = (RuleHolder.OfProject(Cast.ProjectId), FormCast.Where(FilterOperator.Is, form));
        await Rules.MakeAsync(Cast.Mona, rule);
        ISavedViewService views = Cast.Workspace.Server.Api<ISavedViewService>(Cast.Mona.Browser);
        await views.CreateViewAsync(new NewViewForm { Target = PageOf(Cast.ProjectId), Name = "Banners", Settings = new SavedViewSettings { Where = FormCast.Where(FilterOperator.Is, form) } }, Ct);

        long templateId = await Templates(Cast.Mona).SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = Cast.ProjectId, Name = "Kept", TeamId = Cast.ArtId }, Ct);
        long made = (await UseAsync(Cast.Mona, new ProjectFromTemplateForm { TemplateId = templateId, Name = "Again", TeamId = Cast.ArtId, OwnerId = Cast.Mona.Id })).ProjectId;

        ProjectTemplateDetail held = await Templates(Cast.Mona).GetTemplateAsync(templateId, Ct);
        long named = Assert.Single(held.Forms).Id;
        FilterCondition inTemplate = held.Views.Single(view => view.Name == "Banners").Settings.Where!.Conditions[0];
        Assert.Equal([$"{named}"], inTemplate.Values);
        Assert.False(inTemplate.IsUnavailable);
        Assert.Equal(named, Assert.Single((await Parts(Cast.Mona).GetRulesAsync(templateId, Ct)).Rules).Trigger.FormId);
        long own = await OnlyFormOfAsync(made);
        await AssertNamesAsync(made, own);
        long view = (await views.GetViewsAsync(PageOf(made), Ct)).Views.Single(copied => copied.Name == "Banners").Id;
        FilterCondition copy = (await views.GetViewAsync(new ViewReference { Target = PageOf(made), ViewId = view }, Ct)).View!.Settings.Where!.Conditions[0];
        Assert.Equal([$"{own}"], copy.Values);
        Assert.False(copy.IsUnavailable);
    }

    private static RuleTriggerForm ChosenForm(long formId) => new() { Kind = RuleTriggerKind.FormFilledIn, Choice = RuleTriggerChoice.Chosen, FormId = formId };

    private static SavedViewTarget PageOf(long projectId) => new() { Page = SavedViewPage.Project, ProjectId = projectId };

    private async Task<long> OnlyFormOfAsync(long projectId) => Assert.Single((await Forms.Of(Cast.Dina).GetFormsAsync(projectId, Ct)).Forms).Id;

    /// <summary>Fails unless the project's one Rule starts from the Form with <paramref name="formId" />, names it in its condition and needs no fixing.</summary>
    private async Task AssertNamesAsync(long projectId, long formId)
    {
        RuleView rule = Assert.Single(await RulesOfAsync(projectId));
        Assert.Equal((long?)formId, rule.Trigger.FormId);
        Assert.Equal([$"{formId}"], rule.Conditions!.Conditions[0].Values);
        Assert.Empty(rule.Faults);
    }
}
