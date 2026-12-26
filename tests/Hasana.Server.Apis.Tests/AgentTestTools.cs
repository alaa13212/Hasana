using System.ComponentModel;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Rules;
using Hasana.Application.SavedSearches;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Tools only a test server has, which change things as any tool that is not marked read only may, to test what every
///     tool call passes.
/// </summary>
[McpServerToolType]
internal sealed class AgentTestTools(ITaskService tasks, ICommentService comments, ISavedSearchService savedSearches, IFormService forms, IGoalService goals, IGoalConnectionService goalConnections, IGoalProgressService goalProgress, IGoalStatusUpdateService goalUpdates,
    ITaskTemplateService taskTemplates, IRuleService rules, IProjectTemplatePartService templateParts, IProjectTemplateService projectTemplates, IDeletionService deletions)
{
    /// <summary>Configuration for a server that serves HTTP without running the background workers and has these tools.</summary>
    public static void ConfigureWebOnly(IWebHostBuilder builder)
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddMcpServer().WithTools<AgentTestTools>());
    }

    [McpServerTool(Name = "test_assign")]
    public Task AssignAsync(long taskId, long personId, CancellationToken cancellationToken) =>
        tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, PersonId = personId }, cancellationToken);

    [McpServerTool(Name = "test_describe", ReadOnly = false)]
    [Description("Saves a task's description over the one it has now.")]
    public Task DescribeAsync(long taskId, string description, CancellationToken cancellationToken) =>
        tasks.DescribeTaskAsync(new TaskDescriptionForm
        {
            TaskId = taskId,
            Description = description,
        }, cancellationToken);

    [McpServerTool(Name = "test_comment", ReadOnly = false)]
    [Description("Comments on a task.")]
    public Task<long> CommentAsync(long taskId, string body, CancellationToken cancellationToken) =>
        comments.AddCommentAsync(new NewCommentForm { TaskId = taskId, Body = body }, cancellationToken);

    [McpServerTool(Name = "test_save_search", ReadOnly = false)]
    [Description("Saves a search under a name.")]
    public Task<long> SaveSearchAsync(string name, string text, CancellationToken cancellationToken) =>
        savedSearches.SaveSearchAsync(new NewSavedSearchForm { Name = name, Content = new SavedSearchContent { Text = text } }, cancellationToken);

    [McpServerTool(Name = "test_make_form", ReadOnly = false)]
    [Description("Makes a Form in a project.")]
    public Task<long> MakeFormAsync(long projectId, string name, CancellationToken cancellationToken) =>
        forms.CreateFormAsync(new NewFormForm { ProjectId = projectId, Name = name }, cancellationToken);

    [McpServerTool(Name = "test_change_form", ReadOnly = false)]
    [Description("Renames a Form, leaving it one question.")]
    public Task ChangeFormAsync(long formId, string name, CancellationToken cancellationToken) =>
        forms.SaveFormAsync(new FormContentForm
        {
            FormId = formId,
            Name = name,
            Questions = [new FormQuestionForm { Kind = FormQuestionKind.ShortText, Fills = FormAnswerPlace.Name, Label = "What?", IsRequired = true }],
        }, cancellationToken);

    [McpServerTool(Name = "test_set_form_open", ReadOnly = false)]
    [Description("Opens or closes a Form.")]
    public Task SetFormOpenAsync(long formId, bool isOpen, CancellationToken cancellationToken) =>
        forms.SetAudienceAsync(new FormAudienceForm { FormId = formId, Audience = isOpen ? FormAudience.Organisation : FormAudience.Nobody }, cancellationToken);

    [McpServerTool(Name = "test_offer_form", ReadOnly = false)]
    [Description("Offers a Form on its team's Intake.")]
    public Task OfferFormAsync(long formId, CancellationToken cancellationToken) => forms.SetOfferedAsync(new FormOfferForm { FormId = formId, IsOffered = true }, cancellationToken);

    [McpServerTool(Name = "test_make_task_template", ReadOnly = false)]
    [Description("Makes a Task template in a project.")]
    public Task<long> MakeTaskTemplateAsync(long projectId, string name, CancellationToken cancellationToken) =>
        taskTemplates.CreateTemplateAsync(new NewTaskTemplateForm { ProjectId = projectId, Name = name }, cancellationToken);

    [McpServerTool(Name = "test_rename_task_template", ReadOnly = false)]
    [Description("Renames a Task template.")]
    public async Task RenameTaskTemplateAsync(long templateId, string name, CancellationToken cancellationToken)
    {
        TaskTemplateForm form = TaskTemplateForm.From(await taskTemplates.GetTemplateAsync(templateId, cancellationToken));
        form.Name = name;
        await taskTemplates.ChangeTemplateAsync(form, cancellationToken);
    }

    [McpServerTool(Name = "test_delete_task_template", ReadOnly = false)]
    [Description("Deletes a Task template.")]
    public Task DeleteTaskTemplateAsync(long templateId, CancellationToken cancellationToken) => taskTemplates.DeleteTemplateAsync(templateId, cancellationToken);

    [McpServerTool(Name = "test_use_task_template", ReadOnly = false)]
    [Description("Makes a task from a Task template.")]
    public Task<TaskFromTemplate> UseTaskTemplateAsync(long templateId, string name, CancellationToken cancellationToken) =>
        taskTemplates.CreateTaskAsync(new TaskFromTemplateForm { TemplateId = templateId, Name = name }, cancellationToken);

    [McpServerTool(Name = "test_save_rule", ReadOnly = false)]
    [Description("Makes a Rule that starts added tasks, or changes one to do so.")]
    public Task<SavedRule> SaveRuleAsync(long projectId, long? ruleId, CancellationToken cancellationToken) =>
        rules.SaveRuleAsync(new RuleForm { Holder = RuleHolder.OfProject(projectId), RuleId = ruleId, Name = "Start it", Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.InProgress)] }, cancellationToken);

    [McpServerTool(Name = "test_read_intake_rules", ReadOnly = true, UseStructuredContent = true)]
    [Description("Reads the Rules of a team's Intake.")]
    public Task<ProjectRules> ReadIntakeRulesAsync(long teamId, CancellationToken cancellationToken) => rules.GetIntakeRulesAsync(teamId, cancellationToken);

    [McpServerTool(Name = "test_switch_rule", ReadOnly = false)]
    [Description("Switches a Rule off.")]
    public Task SwitchRuleAsync(long ruleId, CancellationToken cancellationToken) => rules.SetOnAsync(new RuleSwitchForm { RuleId = ruleId }, cancellationToken);

    [McpServerTool(Name = "test_move_rule", ReadOnly = false)]
    [Description("Moves a Rule up.")]
    public Task MoveRuleAsync(long ruleId, CancellationToken cancellationToken) => rules.MoveRuleAsync(new MoveRuleForm { RuleId = ruleId, Places = -1 }, cancellationToken);

    [McpServerTool(Name = "test_duplicate_rule", ReadOnly = false)]
    [Description("Copies a Rule.")]
    public Task<long> DuplicateRuleAsync(long ruleId, CancellationToken cancellationToken) =>
        rules.DuplicateRuleAsync(new DuplicateRuleForm { RuleId = ruleId, Name = "Copy" }, cancellationToken);

    [McpServerTool(Name = "test_delete_rule", ReadOnly = false)]
    [Description("Deletes a Rule.")]
    public Task DeleteRuleAsync(long ruleId, CancellationToken cancellationToken) => rules.DeleteRuleAsync(ruleId, cancellationToken);

    [McpServerTool(Name = "test_make_template_form", ReadOnly = false)]
    [Description("Makes a Form in a project template.")]
    public Task<long> MakeTemplateFormAsync(long templateId, string name, CancellationToken cancellationToken) =>
        templateParts.CreateFormAsync(new NewTemplateFormForm { TemplateId = templateId, Name = name }, cancellationToken);

    [McpServerTool(Name = "test_save_template_rule", ReadOnly = false)]
    [Description("Makes a Rule that starts added tasks in a project template.")]
    public Task<SavedRule> SaveTemplateRuleAsync(long templateId, CancellationToken cancellationToken) =>
        templateParts.SaveRuleAsync(new TemplateRuleForm { TemplateId = templateId, Rule = new RuleForm { Name = "Start it", Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.InProgress)] } }, cancellationToken);

    [McpServerTool(Name = "test_switch_template_part", ReadOnly = false)]
    [Description("Switches a Rule of a project template off.")]
    public Task SwitchTemplatePartAsync(long partId, CancellationToken cancellationToken) => templateParts.SwitchPartAsync(new TemplatePartSwitchForm { PartId = partId }, cancellationToken);

    [McpServerTool(Name = "test_move_template_part", ReadOnly = false)]
    [Description("Moves a Form or a Rule of a project template up.")]
    public Task MoveTemplatePartAsync(long partId, CancellationToken cancellationToken) => templateParts.MovePartAsync(new MoveTemplatePartForm { PartId = partId, Places = -1 }, cancellationToken);

    [McpServerTool(Name = "test_delete_template_part", ReadOnly = false)]
    [Description("Deletes a Form or a Rule of a project template.")]
    public Task DeleteTemplatePartAsync(long partId, CancellationToken cancellationToken) => templateParts.DeletePartAsync(partId, cancellationToken);

    [McpServerTool(Name = "test_make_goal", ReadOnly = false)]
    [Description("Makes an Organisation goal.")]
    public Task<long> MakeGoalAsync(string name, CancellationToken cancellationToken) =>
        goals.CreateGoalAsync(new NewGoalForm { Name = name, Period = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31)) }, cancellationToken);

    [McpServerTool(Name = "test_rename_goal", ReadOnly = false)]
    [Description("Renames a goal.")]
    public Task RenameGoalAsync(long goalId, string name, CancellationToken cancellationToken) =>
        goals.RenameAsync(new GoalNameForm { GoalId = goalId, Name = name }, cancellationToken);

    [McpServerTool(Name = "test_delete_form", ReadOnly = false)]
    [Description("Deletes a Form.")]
    public Task DeleteFormAsync(long formId, CancellationToken cancellationToken) => forms.DeleteFormAsync(formId, cancellationToken);

    [McpServerTool(Name = "test_delete_project_template", ReadOnly = false)]
    [Description("Deletes a project template.")]
    public Task DeleteProjectTemplateAsync(long templateId, CancellationToken cancellationToken) => projectTemplates.DeleteTemplateAsync(templateId, cancellationToken);

    [McpServerTool(Name = "test_restore_deleted_item", ReadOnly = false)]
    [Description("Restores a deleted item.")]
    public Task RestoreDeletedItemAsync(DeletedKind kind, long id, CancellationToken cancellationToken) =>
        deletions.RestoreAsync(new DeletedItemForm { Kind = kind, Id = id }, cancellationToken);

    [McpServerTool(Name = "test_delete_goal", ReadOnly = false)]
    [Description("Deletes a goal.")]
    public Task DeleteGoalAsync(long goalId, CancellationToken cancellationToken) => goals.DeleteAsync(goalId, cancellationToken);

    [McpServerTool(Name = "test_measure_goal", ReadOnly = false)]
    [Description("Measures a goal as a percentage.")]
    public Task MeasureGoalAsync(long goalId, CancellationToken cancellationToken) =>
        goalProgress.SetMeasureAsync(new GoalMeasureForm { GoalId = goalId, Kind = GoalMeasureKind.Percentage, Start = 0, Target = 100 }, cancellationToken);

    [McpServerTool(Name = "test_set_goal_value", ReadOnly = false)]
    [Description("Sets a goal's current value.")]
    public Task SetGoalValueAsync(long goalId, CancellationToken cancellationToken) =>
        goalProgress.SetValueAsync(new GoalValueForm { GoalId = goalId, Number = 1 }, cancellationToken);

    [McpServerTool(Name = "test_post_goal_update", ReadOnly = false)]
    [Description("Posts a status update of a goal.")]
    public Task PostGoalUpdateAsync(long goalId, CancellationToken cancellationToken) =>
        goalUpdates.PostAsync(new NewGoalStatusUpdateForm { GoalId = goalId, Value = GoalStatus.OnTrack, Title = "Week one" }, cancellationToken);

    [McpServerTool(Name = "test_close_goal", ReadOnly = false)]
    [Description("Closes a goal.")]
    public Task CloseGoalAsync(long goalId, CancellationToken cancellationToken) =>
        goalUpdates.CloseAsync(new GoalClosingForm { GoalId = goalId, Result = GoalStatus.Achieved }, cancellationToken);

    [McpServerTool(Name = "test_reopen_goal", ReadOnly = false)]
    [Description("Reopens a goal.")]
    public Task ReopenGoalAsync(long goalId, CancellationToken cancellationToken) => goalUpdates.ReopenAsync(goalId, cancellationToken);

    [McpServerTool(Name = "test_connect_project_to_goal", ReadOnly = false)]
    [Description("Connects a project to a goal.")]
    public Task ConnectToGoalAsync(long goalId, long projectId, CancellationToken cancellationToken) =>
        goalConnections.ConnectAsync(new GoalItemForm { GoalId = goalId, Kind = GoalItemKind.Project, ItemId = projectId }, cancellationToken);
}
