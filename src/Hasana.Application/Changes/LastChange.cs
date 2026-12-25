using Hasana.Domain.Templates;

namespace Hasana.Application.Changes;

/// <summary>Who changed something last and when, or who made it when it was never changed.</summary>
public sealed record LastChange(string Name, DateTimeOffset At, bool IsCreation)
{
    /// <summary>The last change of <paramref name="template" />, whose maker and last changer are loaded.</summary>
    public static LastChange From(TemplateBase template) => template is { ChangedBy: { } person, ChangedAt: { } at }
        ? new LastChange(person.Name, at, false)
        : new LastChange(template.CreatedBy.Name, template.CreatedAt, true);
}
