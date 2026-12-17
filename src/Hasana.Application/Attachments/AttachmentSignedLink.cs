namespace Hasana.Application.Attachments;

/// <summary>A stored file read at <paramref name="Address" />, a signed link to the storage.</summary>
public sealed record AttachmentSignedLink(Uri Address) : AttachmentSourceBase;
