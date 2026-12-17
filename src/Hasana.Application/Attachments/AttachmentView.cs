using Hasana.Application.People;
using Hasana.Domain.Attachments;

namespace Hasana.Application.Attachments;

/// <summary>An attachment as a screen lists it; <c>Url</c> is null for a file and <c>CommentId</c> for one that is on no comment.</summary>
/// <param name="CanRemove">Whether the caller may take it off.</param>
public sealed record AttachmentView(
    long Id,
    string Name,
    string? Url,
    long Size,
    bool IsImage,
    PersonSummary AddedBy,
    DateTimeOffset AddedAt,
    bool CanRemove = false,
    long? CommentId = null,
    ScanState Scan = ScanState.Ready)
{
    /// <summary>Where the file is read from, or where the link leads.</summary>
    public string Address => Url ?? AttachmentRoutes.ContentPathOf(Id);
}
