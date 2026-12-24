using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>What starts a <see cref="Rule" />.</summary>
/// <param name="SectionId">The section named when <paramref name="Choice" /> is <see cref="RuleTriggerChoice.Chosen" /> for a move; null when it was removed since.</param>
/// <param name="Status">The status named when <paramref name="Choice" /> is <see cref="RuleTriggerChoice.Chosen" /> for a status.</param>
public readonly record struct RuleTrigger(RuleTriggerKind Kind, RuleTriggerChoice Choice, long? SectionId, WorkStatus? Status)
{
    /// <summary>Whether the trigger names what its choice needs and nothing else.</summary>
    public bool IsComplete => Kind switch
    {
        RuleTriggerKind.AddedToProject => Choice == RuleTriggerChoice.Any && SectionId is null && Status is null,
        RuleTriggerKind.MovedToSection => Choice is RuleTriggerChoice.Any or RuleTriggerChoice.Chosen && Status is null && SectionId.HasValue == (Choice == RuleTriggerChoice.Chosen),
        RuleTriggerKind.StatusSet => Enum.IsDefined(Choice) && SectionId is null && Status.HasValue == (Choice == RuleTriggerChoice.Chosen) && (Status is not { } status || Enum.IsDefined(status)),
        _ => false,
    };

    /// <summary>Whether <paramref name="happening" />, in the Rule's project or to a task it lists, starts the Rule.</summary>
    public bool IsMetBy(TaskHappening happening)
    {
        if (happening.Kind != Kind)
            return false;

        return Choice switch
        {
            RuleTriggerChoice.Any => true,
            RuleTriggerChoice.Chosen => Kind == RuleTriggerKind.MovedToSection ? SectionId is not null && happening.SectionId == SectionId : Status is not null && happening.Status == Status,
            RuleTriggerChoice.AnyCompleted => happening.Status is { } status && status.IsClosed(),
            _ => throw new InvalidOperationException($"No rule trigger choice {Choice}."),
        };
    }
}
