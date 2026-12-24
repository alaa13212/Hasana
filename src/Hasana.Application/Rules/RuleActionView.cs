using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>One action of a Rule.</summary>
/// <param name="SectionId">The section to move to; null for another kind, and once that section was removed.</param>
/// <param name="Status">The status to set; null for another kind.</param>
public sealed record RuleActionView(RuleActionKind Kind, long? SectionId, WorkStatus? Status)
{
    /// <summary>The view of <paramref name="action" />.</summary>
    public static RuleActionView From(RuleAction action) => new(action.Kind, action.SectionId, action.Status);
}
