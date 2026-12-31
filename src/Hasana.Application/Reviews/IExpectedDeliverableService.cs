using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Domain.Reviews;
using Hasana.RemoteService;

namespace Hasana.Application.Reviews;

/// <summary>Changes the Expected deliverables of a task, for its asking side and the lead and Dispatchers of its team and the teams above it, and says what became of them, for whoever may change the task.</summary>
[RemoteService]
public interface IExpectedDeliverableService
{
    /// <summary>What the caller picks from for an Expected deliverable of the task; nothing for somebody who may not change them. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<ExpectedDeliverableOptions> GetOptionsAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>What the missing Expected deliverables of the task go by, in the order they were added. Refuses with <see cref="Refusal.UnknownTask" />.</summary>
    Task<IReadOnlyList<ExpectedDeliverableName>> GetMissingAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>Adds an Expected deliverable at the end of the task's, or changes the one the form names, and tells the assignee.</summary>
    /// <remarks>
    ///     Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ExpectedDeliverableChangeNotAllowed" />, <see cref="Refusal.ClosedTaskExpectedNotChanged" />, <see cref="Refusal.UnknownExpectedDeliverable" />, <see cref="Refusal.ExpectedDeliverableChangedMeanwhile" />, <see cref="Refusal.ExpectedDeliverableHandedOver" />, <see cref="Refusal.ExpectedDeliverableInReview" />,
    ///     <see cref="Refusal.ExpectedDeliverableLimitReached" />, <see cref="Refusal.UnknownDeliverableKind" />, <see cref="Refusal.AssigneeNotApprover" /> or <see cref="Refusal.ReviewReviewerNotAllowed" />.
    /// </remarks>
    Task SaveAsync(ExpectedDeliverableForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes an Expected deliverable off its task and tells the assignee; one that is gone changes nothing. Refuses with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.ExpectedDeliverableChangeNotAllowed" />, <see cref="Refusal.ClosedTaskExpectedNotChanged" />, <see cref="Refusal.ExpectedDeliverableHandedOver" /> or <see cref="Refusal.ExpectedDeliverableInReview" />.
    /// </summary>
    Task RemoveAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken);

    /// <summary>Hands an Expected deliverable over, and tells the asking side when it was the last one missing. One handed over as a Deliverable stands as its review does from then on. A link or file not on the task yet goes there with <see cref="AttachmentPlace.ExpectedDeliverableId" /> instead.</summary>
    /// <remarks>
    ///     Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.ClosedTaskExpectedNotChanged" />, <see cref="Refusal.UnknownExpectedDeliverable" />, <see cref="Refusal.ExpectedDeliverableHandedOver" />, <see cref="Refusal.ExpectedDeliverableInReview" />,
    ///     <see cref="Refusal.ExpectedDeliverableNotNeeded" />, <see cref="Refusal.ExpectedDeliverableNeedsReview" />, <see cref="Refusal.UnknownAttachment" />, <see cref="Refusal.UnknownDeliverable" />, or for what does not suit its kind.
    /// </remarks>
    Task HandOverAsync(HandOverForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an Expected deliverable that was handed over missing again, leaving what it was handed over as on the task; one not handed over stays as it is. Refuses with <see cref="Refusal.UnknownTask" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.ClosedTaskExpectedNotChanged" /> or <see cref="Refusal.UnknownExpectedDeliverable" />.
    /// </summary>
    Task TakeBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken);

    /// <summary>
    ///     Marks an Expected deliverable that is missing or sent back Not needed and tells the asking side. Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ProjectChangeNotAllowed" />,
    ///     <see cref="Refusal.ClosedTaskExpectedNotChanged" />, <see cref="Refusal.UnknownExpectedDeliverable" />, <see cref="Refusal.ExpectedDeliverableHandedOver" />, <see cref="Refusal.ExpectedDeliverableInReview" /> or <see cref="Refusal.ExpectedDeliverableNotNeeded" />.
    /// </summary>
    Task MarkNotNeededAsync(NotNeededForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes an Expected deliverable marked Not needed stand as before that again and tells the assignee, for the asking side, the lead and Dispatchers, and whoever marked it; one that is needed stays as it is.
    ///     Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ExpectedDeliverablePutBackNotAllowed" />, <see cref="Refusal.ClosedTaskExpectedNotChanged" /> or <see cref="Refusal.UnknownExpectedDeliverable" />.
    /// </summary>
    Task PutBackAsync(ExpectedDeliverableKey key, CancellationToken cancellationToken);
}
