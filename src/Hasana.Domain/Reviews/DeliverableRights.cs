namespace Hasana.Domain.Reviews;

/// <summary>What a person may do on a deliverable of a Work review.</summary>
public readonly record struct DeliverableRights(bool IsReviewer, bool CanAnswer, bool CanResubmit, bool CanAttach);
