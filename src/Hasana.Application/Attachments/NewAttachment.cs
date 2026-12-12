namespace Hasana.Application.Attachments;

/// <summary>A file being uploaded: where it goes, the name it came with, its bytes and how many there are when the sender says.</summary>
public sealed record NewAttachment(AttachmentPlace Place, string Name, Stream Content, long? Length = null);
