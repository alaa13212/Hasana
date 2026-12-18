namespace Hasana.Infrastructure.MyWork;

/// <summary>A person's Your move, top first, with the tasks that keep their back mark.</summary>
internal sealed record Arrangement(long PersonId, IReadOnlyList<long> TaskIds, IReadOnlySet<long> Back);
