namespace Hasana.Infrastructure.Changes;

/// <summary>The team with <paramref name="TeamId" /> and the projects a change on it holds too.</summary>
internal readonly record struct TeamHold(long TeamId, long[] ProjectIds);
