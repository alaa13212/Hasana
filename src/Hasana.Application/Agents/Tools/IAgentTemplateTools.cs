using System.ComponentModel;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents.Tools;

/// <summary>The tools that read Task templates and project templates, each as the agent's person may; making and changing them is left to people.</summary>
public interface IAgentTemplateTools
{
    [AgentTool("list_task_templates", "List Task templates", Access = AgentAccess.ReadOnly)]
    [Description("The Task templates of a project you may read, by name, each with the name of the task it makes and how many subtasks that has. create_task makes a task from one by its id as templateId.")]
    Task<AgentPage<TaskTemplateSummary>> ListTaskTemplatesAsync([Description("The project's id.")] long projectId, CancellationToken cancellationToken);

    [AgentTool("get_task_template", "Get a Task template", Access = AgentAccess.ReadOnly)]
    [Description("A Task template of a project you may read, or of a project template you may use, with the task it makes and then its subtasks, each after the one it is under and depth steps deep. " +
                 "startAfter and dueAfter count Working days from the day the template is used. assigneeKind says who a task is given to: a Person, a Team, User (whoever uses the template), Role (whoever fills a Template role) or Nobody. " +
                 "expected lists what each task is expected to hand over, empty for nothing: its name, kind, note and approver, null for none. The approver's kind is Person, Team, Asker (whoever asks for the work when it is handed over), Role or Somebody (whoever hands it over names one); isApproverGone says the person is deactivated or the team retired. No tool changes that list. " +
                 "Projects you may not read are only counted. " + AgentToolText.INLINE_FILES)]
    Task<AgentTaskTemplate> GetTaskTemplateAsync([Description("The template's id.")] long templateId, CancellationToken cancellationToken);

    [AgentTool("list_project_templates", "List project templates", Access = AgentAccess.ReadOnly)]
    [Description("The project templates you may use, by name, each with its kind, owning team and Template roles. One can be used for any team, not only its own: create_project makes a project from one by its id as templateId.")]
    Task<AgentPage<ProjectTemplateSummary>> ListProjectTemplatesAsync(CancellationToken cancellationToken, [Description("The id of a team to list only its templates.")] long? teamId = null);

    [AgentTool("get_project_template", "Get a project template", Access = AgentAccess.ReadOnly)]
    [Description("A project template you may use with everything a project made from it gets: its visibility (projectVisibility), description, sections, fields, tags, views, members, portfolios, review rules, Forms, Rules and Task templates, " +
                 "and the Template roles that create_project fills by their ids. " + AgentToolText.INLINE_FILES)]
    Task<AgentProjectTemplate> GetProjectTemplateAsync([Description("The template's id.")] long templateId, CancellationToken cancellationToken);
}
