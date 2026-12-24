using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>What one action of a <see cref="Rule" /> does to the task that started it.</summary>
/// <param name="SectionId">The section to move to; null for another kind, and once that section was removed.</param>
/// <param name="Status">The status to set; null for another kind.</param>
public readonly record struct RuleEffect(RuleActionKind Kind, long? SectionId, WorkStatus? Status)
{
    /// <summary>Whether the effect names what its kind needs and nothing else.</summary>
    public bool IsComplete => Kind switch
    {
        RuleActionKind.MoveToSection => SectionId is not null && Status is null,
        RuleActionKind.SetStatus => SectionId is null && Status is { } status && RuleStatuses.Settable.Contains(status),
        _ => false,
    };
}
