using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Extensions;

internal static class RichTextExtensions
{
    /// <summary>A stored text as a page shows it: the Markdown to edit, empty unless <paramref name="canEdit" />, and the HTML to read.</summary>
    public static async Task<(string Markdown, string Html)> ShowAsync(this IRichText richText, string stored, bool canEdit, CancellationToken cancellationToken) =>
        (canEdit ? await richText.NameForEditingAsync(stored, cancellationToken) : string.Empty, await richText.RenderAsync(stored, cancellationToken));
}
