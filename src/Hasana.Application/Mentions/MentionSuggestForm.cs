using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Validation;

namespace Hasana.Application.Mentions;

/// <summary>What a person has typed after an @, and where they are writing.</summary>
public sealed class MentionSuggestForm
{
    /// <summary>The most suggestions an answer holds.</summary>
    public const int MAX_COUNT = 8;

    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;

    /// <summary>The task whose text is written, which a mentioned person comes to follow; null for a text on no task.</summary>
    public long? TaskId { get; set; }

    /// <summary>The project whose tasks come before others; null for none.</summary>
    public long? ProjectId { get; set; }
}
