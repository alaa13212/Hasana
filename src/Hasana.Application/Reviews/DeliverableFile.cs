namespace Hasana.Application.Reviews;

/// <summary>A file uploaded for a deliverable that is not asked yet: its id, and the name the form shows it by.</summary>
public sealed record DeliverableFile(long AttachmentId, string Name = "");
