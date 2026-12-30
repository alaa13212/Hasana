namespace Hasana.Domain.Reviews;

/// <summary>A review or decision that cannot go on without a deactivated person: that person, and someone who can ask somebody else.</summary>
public readonly record struct Stall(long PersonId, long MoverId);
