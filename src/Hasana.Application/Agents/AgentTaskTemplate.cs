// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.TaskTemplates;

namespace Hasana.Application.Agents;

/// <summary>A Task template as an agent reads it, of a project or else of a project template, the other being null.</summary>
/// <param name="Tasks">The task the template makes, then its subtasks, each after the one it is under.</param>
public sealed record AgentTaskTemplate(long Id, string Name, AgentNamed? Project, AgentNamed? ProjectTemplate, IReadOnlyList<AgentTemplateTask> Tasks)
{
    /// <summary>The template <paramref name="detail" /> shows, with the description of each of its tasks as an agent reads it, by the task's id.</summary>
    public static AgentTaskTemplate From(TaskTemplateDetail detail, IReadOnlyDictionary<long, string> descriptions) => new(
        detail.Id,
        detail.Name,
        detail.Own is null ? new AgentNamed(detail.Project.Id, detail.Project.Name) : null,
        detail.Own is { } own ? new AgentNamed(own.ProjectTemplateId, detail.Project.Name) : null,
        detail.Tasks.Select(task => AgentTemplateTask.From(task, new AgentTemplateTaskReadout(descriptions.GetValueOrDefault(task.Id, string.Empty), detail.Own))).ToList());
}
