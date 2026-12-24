using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>One action of a Rule, as it is chosen.</summary>
public sealed class RuleActionForm
{
    /// <summary>What the Rule does; null until it is chosen.</summary>
    public RuleActionKind? Kind { get; set; }

    public long? SectionId { get; set; }

    public WorkStatus? Status { get; set; }

    /// <summary>Whether nothing is left to choose.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool IsComplete => Kind switch
    {
        RuleActionKind.MoveToSection => SectionId is not null && Status is null,
        RuleActionKind.SetStatus => SectionId is null && Status is { } status && RuleStatuses.Settable.Contains(status),
        _ => false,
    };

    /// <summary>The answers of <paramref name="action" />, to be changed.</summary>
    public static RuleActionForm From(RuleActionView action) => new() { Kind = action.Kind, SectionId = action.SectionId, Status = action.Status };
}
