using Hasana.Domain;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>A Template role: the id of one the template has, or null for a new one, and its name.</summary>
public sealed record TemplateRoleAnswer(long? Id, string Name) : INamed
{
    long INamed.Id => Id ?? 0;

    /// <summary>The answer that keeps <paramref name="role" /> as it is.</summary>
    public static TemplateRoleAnswer From(ProjectTemplateRole role) => new(role.Id, role.Name);
}
