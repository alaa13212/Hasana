namespace Hasana.Domain.Reviews;

/// <summary>What the list of a task takes over of a set of Expected deliverables.</summary>
/// <param name="Added">Those the list did not hold, in their order.</param>
/// <param name="HasLeftOut">Whether the list has no room for others.</param>
public readonly record struct ExpectedAdditions(IReadOnlyList<ExpectedDeliverableValues> Added, bool HasLeftOut);
