using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Search;

/// <summary>What a person has typed after an operator, to be completed with a name.</summary>
public sealed class SearchSuggestForm
{
    /// <summary>The most suggestions an answer holds.</summary>
    public const int MAX_COUNT = 8;

    public SearchOperator Operator { get; set; }

    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;

    /// <summary>The project whose sections are offered; null for those of every project the caller may read.</summary>
    public long? ProjectId { get; set; }
}
