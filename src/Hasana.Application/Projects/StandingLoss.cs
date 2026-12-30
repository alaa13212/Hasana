using Hasana.Application.People;
using Hasana.Domain.People;

namespace Hasana.Application.Projects;

/// <summary>A person who loses their Project role, their place as Required reviewer or both when a change of a project stops them from reading it.</summary>
/// <param name="RoleLabel">The label of the Project role lost; null for none.</param>
/// <param name="IsRequiredReviewer">Whether the person is one of the project's Required reviewers.</param>
public sealed record StandingLoss(PersonSummary Person, string? RoleLabel, bool IsRequiredReviewer)
{
    /// <summary>What <paramref name="person" /> loses, being named as <paramref name="standing" /> says.</summary>
    public static StandingLoss From(Person person, StandingLossReadout standing) => new(PersonSummary.From(person), standing.RoleLabel, standing.IsRequiredReviewer);
}
