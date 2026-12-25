using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>A file whose bytes are stored, as an attachment on nothing yet, with the bytes themselves when they may be a Wizard round.</summary>
internal readonly record struct StoredFile(Attachment Attachment, byte[]? Whole);
