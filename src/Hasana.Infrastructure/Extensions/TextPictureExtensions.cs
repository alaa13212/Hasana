using Hasana.Domain.Comments;
using Hasana.Infrastructure.Attachments;

namespace Hasana.Infrastructure.Extensions;

/// <summary><see cref="ITextPictures" /> for one text.</summary>
internal static class TextPictureExtensions
{
    /// <summary>As <see cref="ITextPictures.OwnAsync" />.</summary>
    public static async Task<StoredText> OwnAsync(this ITextPictures pictures, TextOwner owner, StoredText text, CancellationToken cancellationToken) =>
        (await pictures.OwnAsync(owner, [text], cancellationToken))[0];

    /// <summary>As <see cref="ITextPictures.CopyAsync" />.</summary>
    public static async Task<string> CopyAsync(this ITextPictures pictures, TextCopy copy, CancellationToken cancellationToken) => (await pictures.CopyAsync([copy], cancellationToken))[0];
}
