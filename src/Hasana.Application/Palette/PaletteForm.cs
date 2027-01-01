using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;

namespace Hasana.Application.Palette;

/// <summary>What a person has typed in the Command palette, and what they opened last.</summary>
public sealed class PaletteForm
{
    /// <summary>The most items of one kind an answer to typed words holds.</summary>
    public const int MAX_COUNT = 5;

    /// <summary>The most tasks and projects opened last that are looked up.</summary>
    public const int MAX_RECENT_COUNT = 10;

    /// <summary>The words typed; empty while nothing is.</summary>
    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;

    /// <summary>The tasks and projects opened last, the latest first: looked up while nothing is typed, and moved up among what typed words find.</summary>
    public IReadOnlyList<MentionLink> Recent { get; set; } = [];
}
