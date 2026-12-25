using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Rules;

/// <summary>Makes tasks for Rules.</summary>
internal interface IRuleTaskMaker
{
    /// <summary>
    ///     Adds the new tasks <paramref name="deed" /> names as subtasks of its task, after those it has, each given and dated as it says; refuses when one of them may not be
    ///     assigned as it says, and then adds none.
    /// </summary>
    Task AddSubtasksAsync(RuleDeed deed, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes the task <paramref name="deed" /> names in the project and section it names, related to the deed's task, whose Requester, or else whose creator, becomes its Requester;
    ///     refuses as <see cref="AddSubtasksAsync" /> does, and with <see cref="Refusal.RelatedLimitReached" /> when the deed's task may have no more Related tasks.
    /// </summary>
    Task CreateAsync(RuleDeed deed, CancellationToken cancellationToken);
}
