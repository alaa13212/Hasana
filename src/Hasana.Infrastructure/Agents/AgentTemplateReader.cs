using Hasana.Application.Agents;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.TaskTemplates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentTemplateReader(HasanaDbContext db, IRichText richText, ITaskTemplateService taskTemplates, IProjectTemplateService projectTemplates, IProjectTemplatePartService parts) : IAgentTemplateReader
{
    public async Task<IReadOnlyList<TaskTemplateSummary>> ListTaskTemplatesAsync(long projectId, CancellationToken cancellationToken) =>
        (await taskTemplates.GetTemplatesAsync(projectId, cancellationToken)).Templates;

    public async Task<AgentTaskTemplate> GetTaskTemplateAsync(long templateId, CancellationToken cancellationToken)
    {
        TaskTemplateDetail detail = await taskTemplates.GetTemplateAsync(templateId, cancellationToken);
        var stored = await db.TaskTemplateTasks.Where(task => task.TaskTemplateId == templateId).Select(task => new { task.Id, task.Description }).ToListAsync(cancellationToken);
        IReadOnlyList<string> named = await richText.NameAllForAgentAsync(stored.Select(task => task.Description).ToList(), isAddressKept: false, cancellationToken);
        return AgentTaskTemplate.From(detail, stored.Zip(named).ToDictionary(pair => pair.First.Id, pair => pair.Second));
    }

    public Task<IReadOnlyList<ProjectTemplateSummary>> ListProjectTemplatesAsync(long? teamId, CancellationToken cancellationToken) =>
        teamId is { } id ? projectTemplates.GetTeamTemplatesAsync(id, cancellationToken) : projectTemplates.GetTemplatesAsync(cancellationToken);

    public async Task<AgentProjectTemplate> GetProjectTemplateAsync(long templateId, CancellationToken cancellationToken)
    {
        ProjectTemplateDetail detail = await projectTemplates.GetTemplateAsync(templateId, cancellationToken);
        string stored = await db.ProjectTemplates.Where(template => template.Id == templateId).Select(template => template.Description).SingleAsync(cancellationToken);
        return AgentProjectTemplate.From(detail, new AgentProjectTemplateReadout(
            (await richText.NameAllForAgentAsync([stored], isAddressKept: false, cancellationToken))[0],
            await projectTemplates.GetReviewRulesAsync(templateId, cancellationToken),
            await parts.GetPartsAsync(templateId, cancellationToken)));
    }
}
