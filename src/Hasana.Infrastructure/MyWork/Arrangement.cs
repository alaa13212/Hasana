namespace Hasana.Infrastructure.MyWork;

/// <summary>The tasks of a person's My Tasks, whoever must act on them, top first, with those that keep their back mark.</summary>
internal sealed record Arrangement(long PersonId, IReadOnlyList<long> TaskIds, IReadOnlySet<long> Back);
