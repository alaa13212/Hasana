using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What a request for approval asks for the Expected deliverables of a task.</summary>
internal interface IExpectedAsks
{
    /// <summary>
    ///     The Expected deliverable of <paramref name="task" /> each of <paramref name="forms" /> that names one is asked for, with its kind, approver and Deliverable loaded; gives
    ///     those forms the name and kind of theirs. Refuses unless the caller may ask for each now, once, naming somebody else than the assignee, with what its kind carries.
    /// </summary>
    Task<IReadOnlyDictionary<DeliverableForm, ExpectedDeliverable>> RequireAskedAsync(TaskItem task, IReadOnlyList<DeliverableForm> forms, CancellationToken cancellationToken);

    /// <summary>Has each Expected deliverable of <paramref name="asked" /> stand as the Deliverable it was asked as, and records on <paramref name="task" /> each approver somebody else was asked in place of.</summary>
    void Begin(TaskItem task, IEnumerable<(ExpectedDeliverable Item, Deliverable Deliverable)> asked);

    /// <summary>Refuses with <see cref="Refusal.ReviewAlreadyRequested" /> unless the task with <paramref name="taskId" /> lists an Expected deliverable, whose review is asked for one at a time.</summary>
    Task RequireListAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The ids of the Deliverables of the task with <paramref name="taskId" /> that Expected deliverables stand as.</summary>
    Task<IReadOnlySet<long>> ReadDeliverableIdsAsync(long taskId, CancellationToken cancellationToken);
}
