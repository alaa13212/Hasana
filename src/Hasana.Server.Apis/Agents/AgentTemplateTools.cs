using System.ComponentModel;
using Hasana.Application.Agents;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.TaskTemplates;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>The tools that read Task templates and project templates, each as the agent's person may; making and changing them is left to people.</summary>
[McpServerToolType]
internal sealed class AgentTemplateTools(IAgentTemplateReader reader)
{
    [McpServerTool(Name = "list_task_templates", Title = "List Task templates", ReadOnly = true, UseStructuredContent = true)]
    [Description("The Task templates of a project you may read, by name, each with the name of the task it makes and how many subtasks that has. create_task makes a task from one by its id as templateId.")]
    public async Task<AgentPage<TaskTemplateSummary>> ListTaskTemplatesAsync([Description("The project's id.")] long projectId, CancellationToken cancellationToken) =>
        new(await reader.ListTaskTemplatesAsync(projectId, cancellationToken));

    [McpServerTool(Name = "get_task_template", Title = "Get a Task template", ReadOnly = true, UseStructuredContent = true)]
    [Description("A Task template of a project you may read, or of a project template you may use, with the task it makes and then its subtasks, each after the one it is under and depth steps deep. " +
                 "startAfter and dueAfter count Working days from the day the template is used. assigneeKind says who a task is given to: a Person, a Team, User (whoever uses the template), Role (whoever fills a Template role) or Nobody. " +
                 "Projects you may not read are only counted. " + AgentToolText.INLINE_FILES)]
    public Task<AgentTaskTemplate> GetTaskTemplateAsync([Description("The template's id.")] long templateId, CancellationToken cancellationToken) => reader.GetTaskTemplateAsync(templateId, cancellationToken);

    [McpServerTool(Name = "list_project_templates", Title = "List project templates", ReadOnly = true, UseStructuredContent = true)]
    [Description("The project templates you may use, by name, each with its kind, owning team and Template roles. One can be used for any team, not only its own: create_project makes a project from one by its id as templateId.")]
    public async Task<AgentPage<ProjectTemplateSummary>> ListProjectTemplatesAsync(CancellationToken cancellationToken, [Description("The id of a team to list only its templates.")] long? teamId = null) =>
        new(await reader.ListProjectTemplatesAsync(teamId, cancellationToken));

    [McpServerTool(Name = "get_project_template", Title = "Get a project template", ReadOnly = true, UseStructuredContent = true)]
    [Description("A project template you may use with everything a project made from it gets: its visibility (projectVisibility), description, sections, fields, tags, views, members, portfolios, review rules, Forms, Rules and Task templates, " +
                 "and the Template roles that create_project fills by their ids. " + AgentToolText.INLINE_FILES)]
    public Task<AgentProjectTemplate> GetProjectTemplateAsync([Description("The template's id.")] long templateId, CancellationToken cancellationToken) => reader.GetProjectTemplateAsync(templateId, cancellationToken);
}
