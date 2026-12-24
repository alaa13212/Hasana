using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>What starts a Rule, as it is chosen.</summary>
public sealed class RuleTriggerForm
{
    /// <summary>What happens to the task; null until it is chosen.</summary>
    public RuleTriggerKind? Kind { get; set; }

    public RuleTriggerChoice Choice { get; set; }

    public long? SectionId { get; set; }

    public WorkStatus? Status { get; set; }

    /// <summary>Whether nothing is left to choose.</summary>
    [Complete(Refusal.IncompleteRule)]
    public bool IsComplete => ToTrigger() is { IsComplete: true };

    /// <summary>The trigger as chosen; null until its kind is.</summary>
    public RuleTrigger? ToTrigger() => Kind is { } kind ? new RuleTrigger(kind, Choice, SectionId, Status) : null;

    /// <summary>The answers of <paramref name="trigger" />, to be changed.</summary>
    public static RuleTriggerForm From(RuleTrigger trigger) => new() { Kind = trigger.Kind, Choice = trigger.Choice, SectionId = trigger.SectionId, Status = trigger.Status };
}
