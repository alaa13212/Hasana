namespace Hasana.Infrastructure.MyWork;

/// <summary>The tasks that are a person's move, top first, with those that keep their back mark.</summary>
internal sealed record Arrangement(long PersonId, IReadOnlyList<long> TaskIds, IReadOnlySet<long> Back);
