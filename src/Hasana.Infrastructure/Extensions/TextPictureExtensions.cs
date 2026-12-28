using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Attachments;

namespace Hasana.Infrastructure.Extensions;

/// <summary><see cref="ITextPictures" /> for one text, and the attachments a stored text names.</summary>
internal static partial class TextPictureExtensions
{
    /// <summary>How the address of an attachment starts in a stored text; its id follows.</summary>
    public const string ATTACHMENT_ADDRESS = "hasana:attachment/";

    /// <summary>As <see cref="ITextPictures.OwnAsync" />.</summary>
    public static async Task<StoredText> OwnAsync(this ITextPictures pictures, TextOwner owner, StoredText text, CancellationToken cancellationToken) =>
        (await pictures.OwnAsync(owner, [text], cancellationToken))[0];

    /// <summary>As <see cref="ITextPictures.CopyAsync" />.</summary>
    public static async Task<string> CopyAsync(this ITextPictures pictures, TextCopy copy, CancellationToken cancellationToken) => (await pictures.CopyAsync([copy], cancellationToken))[0];

    /// <summary>The ids of the attachments whose addresses stand anywhere in <paramref name="stored" />.</summary>
    public static IEnumerable<long> NamedAttachmentIds(this string stored) => stored.Contains(ATTACHMENT_ADDRESS, StringComparison.Ordinal)
        ? AttachmentAddress().Matches(stored).Select(match => long.TryParse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : 0).Where(id => id > 0)
        : [];

    [GeneratedRegex(ATTACHMENT_ADDRESS + "(?<id>[0-9]+)")]
    private static partial Regex AttachmentAddress();
}
