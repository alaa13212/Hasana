namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>The projects and tasks affected when a task and its subtasks are handed over to another owning project.</summary>
internal readonly record struct HandOverReach(long FromProjectId, long ToProjectId, IReadOnlyList<long> TaskIds);
