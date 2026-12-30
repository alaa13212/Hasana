using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Validation;

namespace Hasana.Application.Rules;

/// <summary>What looking for a task to try a Rule on asks: what the Rule belongs to and the words the name has, any task when empty.</summary>
public sealed class RuleTaskQuery : RuleHolderFormBase
{
    /// <summary>The most tasks an answer holds.</summary>
    public const int MAX_COUNT = 8;

    /// <summary>Whether the Rule runs on subtasks too.</summary>
    public bool CanRunOnSubtasks { get; set; }

    [MaxTextLength(Refusal.SearchTooLong, SearchForm.MAX_TEXT_LENGTH)]
    public string Text { get; set; } = string.Empty;
}
