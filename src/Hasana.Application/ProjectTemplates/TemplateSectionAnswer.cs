using Hasana.Domain;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A section of a project template: the id of one the template has, or null for a new one, and its name.</summary>
public sealed record TemplateSectionAnswer(long? Id, string Name) : INamed
{
    long INamed.Id => Id ?? 0;

    /// <summary>The answer that keeps <paramref name="section" /> as it is.</summary>
    public static TemplateSectionAnswer From(ProjectTemplateSection section) => new(section.Id, section.Name);
}
