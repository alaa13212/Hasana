using System.Globalization;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Which of the pictures looked for are shown.</summary>
/// <param name="InTexts">The ids of those a saved text shows, whatever it belongs to, also when that is Deleted.</param>
/// <param name="InDrafts">The ids of those a draft shows.</param>
internal readonly record struct ShownPictures(long[] InTexts, long[] InDrafts)
{
    public static ShownPictures None { get; } = new([], []);

    public static ShownPictures From(IEnumerable<FoundInText> found)
    {
        ILookup<bool, long> idsByDraft = found.ToLookup(picture => picture.IsInDraft, picture => long.Parse(picture.Id, CultureInfo.InvariantCulture));
        return new ShownPictures([.. idsByDraft[false]], [.. idsByDraft[true]]);
    }
}

/// <summary>A picture found in a text, or in a draft when <paramref name="IsInDraft" />.</summary>
internal sealed record FoundInText(string Id, bool IsInDraft);
