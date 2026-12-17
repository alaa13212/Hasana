using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>A file read back: its name, how it is served and where its bytes come from.</summary>
public sealed record AttachmentContent(string Name, AttachmentMedia Media, string Disposition, AttachmentSource Source);
