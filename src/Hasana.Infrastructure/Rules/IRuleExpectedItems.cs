using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Adds what a Rule expects to the Expected deliverables of a task.</summary>
internal interface IRuleExpectedItems
{
    /// <summary>
    ///     Adds the items <paramref name="deed" /> names, but those the task has under the same name and kind, and tells the assignee once; notes when the task has no room for all.
    ///     Refuses with <see cref="Refusal.ClosedTaskExpectedNotChanged" /> on a closed task.
    /// </summary>
    Task<RuleRunNote?> AddAsync(RuleDeed deed, CancellationToken cancellationToken);

    /// <summary>
    ///     What each complete action of the Rule in <paramref name="form" /> that adds items, on the way through the Branches with <paramref name="takenIds" />, would add to the task as it
    ///     stands, one after the other, or why it would be skipped.
    /// </summary>
    Task<IReadOnlyList<RuleTrialAddition>> TryAsync(RuleTrialForm form, IReadOnlySet<Guid> takenIds, CancellationToken cancellationToken);
}
