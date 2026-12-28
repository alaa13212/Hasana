using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>The file <paramref name="Source" /> once its bytes are stored, as an attachment on nothing yet, with the bytes themselves when they may be a Wizard round.</summary>
internal readonly record struct StoredFile(FileIntake Source, Attachment Attachment, byte[]? Whole);
