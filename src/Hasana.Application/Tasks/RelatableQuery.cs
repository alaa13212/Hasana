using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Validation;

namespace Hasana.Application.Tasks;

/// <summary>What looking for a task to relate to another asks: the other task and the words the name has.</summary>
public sealed class RelatableQuery
{
    /// <summary>The most tasks an answer holds.</summary>
    public const int MAX_COUNT = 8;

    public long TaskId { get; set; }

    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;
}
