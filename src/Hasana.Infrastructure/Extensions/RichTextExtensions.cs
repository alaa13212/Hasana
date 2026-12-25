using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Extensions;

internal static class RichTextExtensions
{
    /// <summary><paramref name="stored" /> as <see cref="IRichText.ShowAllAsync" /> answers it.</summary>
    public static async Task<ShownText> ShowAsync(this IRichText richText, string stored, bool canEdit, CancellationToken cancellationToken) =>
        (await richText.ShowAllAsync([stored], canEdit, cancellationToken))[0];

    /// <summary>What <paramref name="reading" /> holds of <paramref name="update" />, with its two parts as <see cref="IRichText.ShowAllAsync" /> answers them.</summary>
    public static async Task<StatusUpdateReadout> ReadOutAsync(this IRichText richText, IStatusUpdate update, StatusUpdateReading reading, CancellationToken cancellationToken)
    {
        IReadOnlyList<ShownText> shown = await richText.ShowAllAsync([update.CurrentProgress, update.NextSteps], reading.CanEdit, cancellationToken);
        return new StatusUpdateReadout(reading.CanEdit, shown[0].Markdown, shown[0].Html, shown[1].Markdown, shown[1].Html, reading.Likes);
    }

    /// <summary>The start of each of <paramref name="texts" /> as <see cref="IRichText.ExcerptAsync" /> answers it.</summary>
    public static Task<IReadOnlyList<string>> ExcerptAsync(this IRichText richText, IEnumerable<string> texts, int length, CancellationToken cancellationToken) =>
        richText.ExcerptAsync(texts.Select(text => new ExcerptSource(text, [])).ToList(), length, cancellationToken);
}
