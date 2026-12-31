namespace Hasana.Domain.Reviews;

/// <summary>A person who cannot answer now and whom a review or decision cannot go on without, and whether they are the assignee whose own work it is, and not deactivated.</summary>
public readonly record struct Staller(long PersonId, bool IsAssignee = false);
