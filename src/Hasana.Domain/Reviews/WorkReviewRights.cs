namespace Hasana.Domain.Reviews;

/// <summary>What a person may do on a task's Work review.</summary>
public readonly record struct WorkReviewRights(bool IsReviewer, bool CanChange, bool CanCancel);
