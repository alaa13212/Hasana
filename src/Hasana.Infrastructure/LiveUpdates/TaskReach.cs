namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>Tasks, and the project that owns them, whose reach is wanted.</summary>
internal readonly record struct TaskReach(long ProjectId, IReadOnlyList<long> TaskIds);
