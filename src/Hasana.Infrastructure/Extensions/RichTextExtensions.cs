using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Extensions;

internal static class RichTextExtensions
{
    /// <summary><paramref name="stored" /> as <see cref="IRichText.ShowAllAsync" /> answers it.</summary>
    public static async Task<ShownText> ShowAsync(this IRichText richText, string stored, bool canEdit, CancellationToken cancellationToken) =>
        (await richText.ShowAllAsync([stored], canEdit, cancellationToken))[0];
}
