namespace Hasana.Infrastructure.Attachments;

/// <summary>The files uploaded together, and the id of the person among whose unsent files they count; null for files that count for nobody.</summary>
internal sealed record UploadBatch(IReadOnlyList<FileIntake> Files, long? PersonId)
{
    /// <summary>Whether the files are never unsent: what they go on holds them once they are stored, so only what the person uploads at the same time counts beside them.</summary>
    public bool IsSentAtOnce { get; init; }
}
