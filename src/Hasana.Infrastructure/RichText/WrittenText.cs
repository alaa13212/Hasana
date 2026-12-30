using Hasana.Application.Validation;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.RichText;

/// <summary>A text as an editor sends it to be saved.</summary>
/// <param name="Turn">Which of its editor's saves this is.</param>
internal sealed record WrittenText(StoredText Text, SaveTurn Turn)
{
    /// <summary>What it was written over, for one that waited before it was sent; null for one that replaces whatever stands.</summary>
    public WrittenOver? Over { get; init; }

    /// <summary>Which writing of the text its writer started from; null when nobody tells.</summary>
    public int? StartedFrom { get; init; }

    /// <summary><paramref name="text" /> as <paramref name="form" /> sends it.</summary>
    public static WrittenText From(DescriptionFormBase form, StoredText text) => new(text, form.Turn) { Over = form.Over, StartedFrom = form.StartedFrom };
}
