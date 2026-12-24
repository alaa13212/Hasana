using System.ComponentModel;
using Hasana.Application.Comments;
using Hasana.Application.Forms;
using Hasana.Application.Goals;
using Hasana.Application.Rules;
using Hasana.Application.SavedSearches;
using Hasana.Application.Tasks;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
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
internal sealed class AgentTestTools(ITaskService tasks, ICommentService comments, ISavedSearchService savedSearches, IFormService forms, IGoalService goals, IRuleService rules)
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
    public async Task DescribeAsync(long taskId, string description, CancellationToken cancellationToken) =>
        await tasks.DescribeTaskAsync(new TaskDescriptionForm
        {
            TaskId = taskId,
            Description = description,
            PreviousDescription = (await tasks.GetTaskAsync(taskId, cancellationToken)).Description,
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
        forms.SetOpenAsync(new FormOpenForm { FormId = formId, IsOpen = isOpen }, cancellationToken);

    [McpServerTool(Name = "test_save_rule", ReadOnly = false)]
    [Description("Makes a Rule that starts added tasks, or changes one to do so.")]
    public Task<long> SaveRuleAsync(long projectId, long? ruleId, CancellationToken cancellationToken) =>
        rules.SaveRuleAsync(new RuleForm { ProjectId = projectId, RuleId = ruleId, Name = "Start it", Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.InProgress)] }, cancellationToken);

    [McpServerTool(Name = "test_switch_rule", ReadOnly = false)]
    [Description("Switches a Rule off.")]
    public Task SwitchRuleAsync(long ruleId, CancellationToken cancellationToken) => rules.SetOnAsync(new RuleSwitchForm { RuleId = ruleId }, cancellationToken);

    [McpServerTool(Name = "test_move_rule", ReadOnly = false)]
    [Description("Moves a Rule up.")]
    public Task MoveRuleAsync(long ruleId, CancellationToken cancellationToken) => rules.MoveRuleAsync(new MoveRuleForm { RuleId = ruleId, Places = -1 }, cancellationToken);

    [McpServerTool(Name = "test_delete_rule", ReadOnly = false)]
    [Description("Deletes a Rule.")]
    public Task DeleteRuleAsync(long ruleId, CancellationToken cancellationToken) => rules.DeleteRuleAsync(ruleId, cancellationToken);

    [McpServerTool(Name = "test_make_goal", ReadOnly = false)]
    [Description("Makes an Organisation goal.")]
    public Task<long> MakeGoalAsync(string name, CancellationToken cancellationToken) =>
        goals.CreateGoalAsync(new NewGoalForm { Name = name, Period = GoalPeriod.Between(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 31)) }, cancellationToken);

    [McpServerTool(Name = "test_rename_goal", ReadOnly = false)]
    [Description("Renames a goal.")]
    public Task RenameGoalAsync(long goalId, string name, CancellationToken cancellationToken) =>
        goals.RenameAsync(new GoalNameForm { GoalId = goalId, Name = name }, cancellationToken);
}
