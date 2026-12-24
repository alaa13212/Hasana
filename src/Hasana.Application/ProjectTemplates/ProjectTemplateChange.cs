using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>Who changed a project template last and when, or who made it when it was never changed.</summary>
public sealed record ProjectTemplateChange(string Name, DateTimeOffset At, bool IsCreation)
{
    /// <summary>The last change of <paramref name="template" />, whose maker and last changer are loaded.</summary>
    public static ProjectTemplateChange From(ProjectTemplate template) => template is { ChangedBy: { } person, ChangedAt: { } at }
        ? new ProjectTemplateChange(person.Name, at, false)
        : new ProjectTemplateChange(template.CreatedBy.Name, template.CreatedAt, true);
}
