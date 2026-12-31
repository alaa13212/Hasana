namespace Hasana.Application.Reviews;

/// <summary>Which Expected deliverable to hand over, as an attachment of its task or one of the task's approved Deliverables; as neither when it has no kind.</summary>
public sealed record HandOverForm(ExpectedDeliverableKey Expected, long? AttachmentId = null, long? DeliverableId = null);
