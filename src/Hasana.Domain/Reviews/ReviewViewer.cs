namespace Hasana.Domain.Reviews;

/// <summary>A person looking at or acting on a task's reviews; <paramref name="IsClosedByReview" /> is whether its Work review closed the task, which a new round reopens.</summary>
public readonly record struct ReviewViewer(long PersonId, bool CanChange, bool IsTaskClosed, bool CanRoute = false, bool IsClosedByReview = false);
