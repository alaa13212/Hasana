using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>A file read back: how it is served and where its bytes come from.</summary>
public sealed record AttachmentContent(AttachmentMedia Media, string Disposition, AttachmentSourceBase Source);
