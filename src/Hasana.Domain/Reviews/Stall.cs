namespace Hasana.Domain.Reviews;

/// <summary>A review or decision that cannot go on without a deactivated person: that person, and the Author who can ask somebody else.</summary>
public readonly record struct Stall(long PersonId, long AuthorId);
