using Hasana.Domain;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A tag of a project template: the id of one the template lists, or null for one to add, and its name.</summary>
public sealed record TemplateTagAnswer(long? Id, string Name) : INamed
{
    long INamed.Id => Id ?? 0;
}
