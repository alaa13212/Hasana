using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Extensions;

internal static class RichTextExtensions
{
    /// <summary><paramref name="stored" /> as <see cref="IRichText.ShowAllAsync" /> answers it.</summary>
    public static async Task<ShownText> ShowAsync(this IRichText richText, string stored, bool canEdit, CancellationToken cancellationToken) =>
        (await richText.ShowAllAsync([stored], canEdit, cancellationToken))[0];

    /// <summary>The start of each of <paramref name="texts" /> as <see cref="IRichText.ExcerptAsync" /> answers it.</summary>
    public static Task<IReadOnlyList<string>> ExcerptAsync(this IRichText richText, IEnumerable<string> texts, int length, CancellationToken cancellationToken) =>
        richText.ExcerptAsync(texts.Select(text => new ExcerptSource(text, [])).ToList(), length, cancellationToken);
}
