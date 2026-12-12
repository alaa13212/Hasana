using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>A file read back: its name, how it is served and its bytes, which the receiver disposes.</summary>
public sealed record AttachmentContent(string Name, AttachmentMedia Media, Stream Content);
