using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.TaskTemplates;

namespace Hasana.Application.Agents;

/// <summary>The Task templates and project templates an agent reads, as its person may; on the server only.</summary>
public interface IAgentTemplateReader
{
    /// <summary>The Task templates of a project, by name; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<IReadOnlyList<TaskTemplateSummary>> ListTaskTemplatesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>A Task template with its tasks; refuses with <see cref="Refusal.UnknownTaskTemplate" />.</summary>
    Task<AgentTaskTemplate> GetTaskTemplateAsync(long templateId, CancellationToken cancellationToken);

    /// <summary>The project templates the person may use, those of one team when <paramref name="teamId" /> names it, by name.</summary>
    Task<IReadOnlyList<ProjectTemplateSummary>> ListProjectTemplatesAsync(long? teamId, CancellationToken cancellationToken);

    /// <summary>A project template with everything it holds; refuses with <see cref="Refusal.UnknownProjectTemplate" />.</summary>
    Task<AgentProjectTemplate> GetProjectTemplateAsync(long templateId, CancellationToken cancellationToken);
}
