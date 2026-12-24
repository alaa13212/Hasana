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
    public bool IsComplete => ToEffect() is { IsComplete: true };

    /// <summary>What the action does, as chosen; null until its kind is.</summary>
    public RuleEffect? ToEffect() => Kind is { } kind ? new RuleEffect(kind, SectionId, Status) : null;

    /// <summary>The answers of <paramref name="effect" />, to be changed.</summary>
    public static RuleActionForm From(RuleEffect effect) => new() { Kind = effect.Kind, SectionId = effect.SectionId, Status = effect.Status };
}
