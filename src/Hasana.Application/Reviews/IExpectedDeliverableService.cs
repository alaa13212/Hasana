using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Reviews;

/// <summary>Changes the Expected deliverables of a task, for its asking side and the lead and Dispatchers of its team and the teams above it.</summary>
[RemoteService]
public interface IExpectedDeliverableService
{
    /// <summary>What the caller picks from for an Expected deliverable of the task; nothing for somebody who may not change them. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<ExpectedDeliverableOptions> GetOptionsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Adds an Expected deliverable at the end of the task's, or changes the one the form names, and tells the assignee.</summary>
    /// <remarks>
    ///     Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ExpectedDeliverableChangeNotAllowed" />, <see cref="Refusal.ClosedTaskExpectedNotChanged" />, <see cref="Refusal.UnknownExpectedDeliverable" />, <see cref="Refusal.ExpectedDeliverableChangedMeanwhile" />,
    ///     <see cref="Refusal.ExpectedDeliverableLimitReached" />, <see cref="Refusal.UnknownDeliverableKind" />, <see cref="Refusal.AssigneeNotApprover" /> or <see cref="Refusal.ReviewReviewerNotAllowed" />.
    /// </remarks>
    Task SaveAsync(ExpectedDeliverableForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes an Expected deliverable off its task and tells the assignee; one that is gone changes nothing. Refuses with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.ExpectedDeliverableChangeNotAllowed" /> or <see cref="Refusal.ClosedTaskExpectedNotChanged" />.
    /// </summary>
    Task RemoveAsync(RemoveExpectedDeliverableForm form, CancellationToken cancellationToken);
}
