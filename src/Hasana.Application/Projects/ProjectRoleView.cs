using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A person and the label of their Project role.</summary>
public sealed record ProjectRoleView(PersonSummary Person, string Label)
{
    /// <summary>The view of a role, whose person is loaded.</summary>
    public static ProjectRoleView From(ProjectRole role) => new(PersonSummary.From(role.Person), role.Label);

    /// <summary>The view of <paramref name="person" /> holding the role called <paramref name="label" />.</summary>
    public static ProjectRoleView Of(PersonSummary person, string label) => new(person, label);
}
