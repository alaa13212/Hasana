namespace Hasana.Application.Capacity;

/// <summary>A member's Weekly capacity for every measure the workspace has.</summary>
/// <param name="PersonId">The member.</param>
/// <param name="Lines">Task count first, then each Number and Duration custom field name by name.</param>
public sealed record MemberWeeklyCapacities(long PersonId, IReadOnlyList<WeeklyCapacityLine> Lines);
