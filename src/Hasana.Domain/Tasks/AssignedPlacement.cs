namespace Hasana.Domain.Tasks;

/// <summary>A task going where <paramref name="Placement" /> says at <paramref name="At" />.</summary>
/// <param name="AssignerId">The id of the person who sends it there; null when a Rule, an import or an approval does.</param>
public readonly record struct AssignedPlacement(AssignmentPlacement Placement, long? AssignerId, DateTimeOffset At);
