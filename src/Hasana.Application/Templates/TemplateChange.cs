using Hasana.Domain.Templates;

namespace Hasana.Application.Templates;

/// <summary>Who changed a template last and when, or who made it when it was never changed.</summary>
public sealed record TemplateChange(string Name, DateTimeOffset At, bool IsCreation)
{
    /// <summary>The last change of <paramref name="template" />, whose maker and last changer are loaded.</summary>
    public static TemplateChange From(TemplateBase template) => template is { ChangedBy: { } person, ChangedAt: { } at }
        ? new TemplateChange(person.Name, at, false)
        : new TemplateChange(template.CreatedBy.Name, template.CreatedAt, true);
}
