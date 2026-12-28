namespace Hasana.Infrastructure.Attachments;

/// <summary>The files uploaded together, and the id of the person among whose unsent files they count; null for files that count for nobody.</summary>
internal sealed record UploadBatch(IReadOnlyList<FileIntake> Files, long? PersonId);
