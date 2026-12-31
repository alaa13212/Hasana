namespace Hasana.Domain.Reviews;

/// <summary>A review or decision that cannot go on without a person who cannot answer now: that person, and someone who can ask somebody else.</summary>
public readonly record struct Stall(Staller By, long MoverId);
