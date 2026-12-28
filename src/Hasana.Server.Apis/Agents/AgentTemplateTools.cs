using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.TaskTemplates;

namespace Hasana.Server.Apis.Agents;

internal sealed class AgentTemplateTools(IAgentTemplateReader reader) : IAgentTemplateTools
{
    public async Task<AgentPage<TaskTemplateSummary>> ListTaskTemplatesAsync(long projectId, CancellationToken cancellationToken) =>
        new(await reader.ListTaskTemplatesAsync(projectId, cancellationToken));

    public Task<AgentTaskTemplate> GetTaskTemplateAsync(long templateId, CancellationToken cancellationToken) => reader.GetTaskTemplateAsync(templateId, cancellationToken);

    public async Task<AgentPage<ProjectTemplateSummary>> ListProjectTemplatesAsync(CancellationToken cancellationToken, long? teamId) =>
        new(await reader.ListProjectTemplatesAsync(teamId, cancellationToken));

    public Task<AgentProjectTemplate> GetProjectTemplateAsync(long templateId, CancellationToken cancellationToken) => reader.GetProjectTemplateAsync(templateId, cancellationToken);
}
