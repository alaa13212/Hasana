namespace Hasana.Domain.Reviews;

/// <summary>A person looking at or acting on a task's reviews; <paramref name="IsClosedByReview" /> is whether its Work review closed the task, which a new round reopens, and <paramref name="IsBarredFromReview" /> whether they may no longer review the task.</summary>
public readonly record struct ReviewViewer(long PersonId, bool CanChange, bool IsTaskClosed, bool CanRoute = false, bool IsClosedByReview = false, bool IsBarredFromReview = false);
