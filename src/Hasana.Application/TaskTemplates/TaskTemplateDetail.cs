using Hasana.Application.Templates;
using Hasana.Domain.TaskTemplates;

namespace Hasana.Application.TaskTemplates;

/// <summary>A Task template with everything it holds.</summary>
public sealed record TaskTemplateDetail
{
    public required long Id { get; init; }

    /// <summary>The version a change of the template names.</summary>
    public required int Version { get; init; }

    public required string Name { get; init; }

    public required TaskTemplateProject Project { get; init; }

    /// <summary>What the project template it belongs to has for its tasks; null for a template of a project.</summary>
    public TemplateOwnLists? Own { get; init; }

    /// <summary>The task the template makes, then its subtasks, each after the one it is under.</summary>
    public required IReadOnlyList<TemplateTaskView> Tasks { get; init; }

    /// <summary>Whether the caller may change and delete the template.</summary>
    public required bool CanChange { get; init; }

    /// <summary>Who changed the template last; null for a caller who may not change it.</summary>
    public required TemplateChange? LastChange { get; init; }

    /// <summary>The detail of <paramref name="template" />, whose project or project template, maker and last changer are loaded.</summary>
    public static TaskTemplateDetail From(TaskTemplate template, TaskTemplateReadout readout) => new()
    {
        Id = template.Id,
        Version = template.Version,
        Name = template.Name,
        Project = template.Project is { } project ? TaskTemplateProject.From(project) : TaskTemplateProject.From(template.ProjectTemplate!),
        Own = readout.Own,
        Tasks = readout.Tasks,
        CanChange = readout.CanChange,
        LastChange = readout.CanChange ? TemplateChange.From(template) : null,
    };
}
