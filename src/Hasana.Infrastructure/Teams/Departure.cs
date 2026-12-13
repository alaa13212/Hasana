namespace Hasana.Infrastructure.Teams;

/// <summary>A person leaving a team.</summary>
internal readonly record struct Departure(long PersonId, long TeamId);
