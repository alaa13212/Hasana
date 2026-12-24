using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.RichText;

/// <summary>
///     What a <c>hasana:</c> link shows now: the item's current text and, when the app has a page for it, that page's address.
///     A private item has no text and no address, only its kind; an attached file also says how a browser shows it, how wide when it is a picture, and where it stands with the malware scanner,
///     and one that a click opens in the Attachment viewer its id in <paramref name="ViewedId" />.
/// </summary>
internal readonly record struct LinkedItem(string Text, string? Address, MentionKind? PrivateKind = null, AttachmentDisplay? File = null, ScanState Scan = ScanState.Ready, PictureSize Size = MentionLink.DEFAULT_SIZE, long? ViewedId = null)
{
    /// <summary>The stand-in for an item of <paramref name="kind" /> the reader may not read or that does not exist.</summary>
    public static LinkedItem Private(MentionKind kind) => new(string.Empty, null, kind);
}
