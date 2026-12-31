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

    /// <summary>What each of <paramref name="actions" /> that adds items, by its place in the whole Rule, would add to the task with <paramref name="taskId" /> as it stands, one after the other.</summary>
    Task<IReadOnlyList<RuleTrialAddition>> TryAsync(long taskId, IReadOnlyList<(int Position, RuleExpected Expected)> actions, CancellationToken cancellationToken);
}
