using Hasana.Application.Filtering;
using Hasana.Application.Forms;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.TaskTemplates;
using Hasana.Application.Teams;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Rules, Forms and Task templates of a project template tell of a team they name, before and after it is retired or deleted.</summary>
public sealed class TeamInProjectTemplateTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    private ITeamRemovalService Removals => Cast.Workspace.Server.Api<ITeamRemovalService>(Cast.Workspace.Admin.Browser);

    [Fact]
    public async Task A_Rule_is_told_wherever_it_names_the_team_and_only_counted_in_a_Private_template()
    {
        await AddRuleAsync(("Trigger", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToTeam, Choice = RuleTriggerChoice.Chosen, TeamId = AirId }), RuleCast.Say("Hello"));
        await AddRuleAsync(("Action", RuleCast.Added), RuleCast.SendTo(AirId));
        await AddRuleAsync(("New task", RuleCast.Added), RuleCast.AddSubtasks(new RuleNewTaskForm { Name = "Fly", TeamId = AirId }));
        await AddRuleAsync(("Comment", RuleCast.Added), RuleCast.Say($"Ask [Air]({new MentionLink(MentionKind.Team, AirId).ToAddress()})"));
        RuleForm asking = RuleOf(("Condition", RuleCast.Added), RuleCast.Say("Hello"));
        asking.Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.AssigneeTeam, Operator = FilterOperator.Is, Values = [AirId.ToInvariantString()] }] };
        await Parts(Cast.Mona).SaveRuleAsync(new TemplateRuleForm { TemplateId = Template.Id, Rule = asking }, Ct);
        await AddRuleAsync(("Another team", RuleCast.Added), RuleCast.SendTo(Cast.ArtId));

        TeamUses open = (await Removals.CheckAsync(AirId, TeamRemoval.Delete, Ct)).Uses;
        await MakePrivateAsync();
        TeamUses hidden = (await Removals.CheckAsync(AirId, TeamRemoval.Delete, Ct)).Uses;

        Assert.Equal(["Trigger", "Action", "New task", "Comment", "Condition"], open.TemplateRules.Select(rule => rule.Name));
        Assert.Equal(0, open.HiddenTemplateRuleCount);
        Assert.Empty(hidden.TemplateRules);
        Assert.Equal(5, hidden.HiddenTemplateRuleCount);
    }

    [Fact]
    public async Task A_Form_of_the_template_that_names_a_retired_team_is_saved_while_its_target_stays()
    {
        long form = await AddFormAsync(new FormTarget(AirId));
        await Removals.RetireAsync(AirId, Ct);

        await SaveFormAsync(form, content => content.Introduction = "Tell us more");

        FormContentForm saved = (await Parts(Cast.Mona).GetFormAsync(form, Ct)).Content;
        Assert.Equal((new FormTarget(AirId), "Tell us more"), (saved.Target, saved.Introduction));
        await SaveFormAsync(form, content => content.Target = FormTarget.NOBODY);
        await TestWorkspace.AssertRefusedAsync(Refusal.TeamRetired, () => SaveFormAsync(form, content => content.Target = new FormTarget(AirId)));
    }

    [Fact]
    public async Task A_deleted_team_is_told_in_the_Forms_and_Task_templates_of_the_template_until_someone_picks_again()
    {
        long form = await AddFormAsync(new FormTarget(AirId));
        await AddTaskTemplateAsync("Launch", content => content.Tasks[0].Assignee = TemplateAssignee.Team(AirId));
        long taskTemplate = Assert.Single((await Parts(Cast.Mona).GetPartsAsync(Template.Id, Ct)).TaskTemplates).Id;

        await Removals.DeleteAsync(AirId, Ct);
        await SaveFormAsync(form, content => content.Introduction = "Tell us more");

        TemplateFormDetail marked = await Parts(Cast.Mona).GetFormAsync(form, Ct);
        Assert.Equal((FormTarget.InPlaceOf(AirId), "Air"), (marked.Content.Target, marked.Form.DeletedTeamName));
        TemplateTaskView task = Assert.Single((await TaskTemplates(Cast.Mona).GetTemplateAsync(taskTemplate, Ct)).Tasks);
        Assert.Equal((TemplateAssignee.NOBODY with { DeletedTeamId = AirId }, "Air"), (task.Assignee, task.DeletedTeamName));

        await SaveFormAsync(form, content => content.Target = FormTarget.NOBODY);
        TemplateFormDetail picked = await Parts(Cast.Mona).GetFormAsync(form, Ct);
        Assert.Equal((FormTarget.NOBODY, null), (picked.Content.Target, picked.Form.DeletedTeamName));
    }

    private async Task MakePrivateAsync()
    {
        ProjectTemplateForm form = ProjectTemplateForm.From(await Templates(Cast.Mona).GetTemplateAsync(Template.Id, Ct));
        form.Visibility = ItemVisibility.Private;
        await Templates(Cast.Mona).ChangeTemplateAsync(form, Ct);
    }

    private async Task<long> AddFormAsync(FormTarget target)
    {
        long id = await Parts(Cast.Mona).CreateFormAsync(new NewTemplateFormForm { TemplateId = Template.Id, Name = "Banner request" }, Ct);
        await SaveFormAsync(id, content => content.Target = target);
        return id;
    }

    private async Task SaveFormAsync(long id, Action<FormContentForm> change)
    {
        TemplateFormDetail form = await Parts(Cast.Mona).GetFormAsync(id, Ct);
        change(form.Content);
        await Parts(Cast.Mona).SaveFormAsync(new TemplateFormContentForm { Content = form.Content, Version = form.Version }, Ct);
    }
}
