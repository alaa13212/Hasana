using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the Expected deliverables of a task, who asks for its work and what the caller may do with them.</summary>
internal interface IExpectedDeliverables
{
    /// <summary>The Expected deliverables of <paramref name="task" />, which needs its project loaded, for a caller who may change the task when <paramref name="canChangeTask" />.</summary>
    Task<ExpectedDeliverablesView> ReadAsync(TaskItem task, bool canChangeTask, CancellationToken cancellationToken);

    /// <summary>The Expected deliverable with <paramref name="id" /> and its kind, tracked; null when the task with <paramref name="taskId" /> has none by that id.</summary>
    Task<ExpectedDeliverable?> FindAsync(long taskId, long id, CancellationToken cancellationToken);

    /// <summary>The caller before the Expected deliverables of <paramref name="task" />, which needs its project loaded, who may change the task when <paramref name="canChangeTask" />.</summary>
    Task<ExpectedViewer> ReadViewerAsync(TaskItem task, bool canChangeTask, CancellationToken cancellationToken);

    /// <summary>
    ///     The person or team each of <paramref name="named" /> would be were the work of <paramref name="task" />, which needs its project loaded, handed over now. One that is left out cannot be
    ///     worked out, as the assignee, a person who may no longer review the task, a retired team or a role nobody filled: whoever hands the work over then names somebody.
    /// </summary>
    Task<IReadOnlyDictionary<ExpectedApprover, ExpectedApproverView>> WorkOutApproversAsync(TaskItem task, IReadOnlyCollection<ExpectedApprover> named, CancellationToken cancellationToken);

    /// <summary>The ids of the attachments of <paramref name="task" /> that nobody may take off now, for what was handed over as them.</summary>
    Task<IReadOnlySet<long>> ReadFixedAttachmentIdsAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The ids of the people who ask for the work of <paramref name="task" />, the leads and Dispatchers of its team not among them.</summary>
    Task<IReadOnlySet<long>> ReadAskingPersonIdsAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Does as <see cref="ReadAskingPersonIdsAsync(TaskItem, CancellationToken)" /> for each of <paramref name="tasks" />, by task id, in the same queries however many there are.</summary>
    Task<IReadOnlyDictionary<long, IReadOnlySet<long>>> ReadAskingPersonIdsAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken);

    /// <summary>What the missing Expected deliverables of the tasks with <paramref name="taskIds" /> go by, by task id, as they were last saved.</summary>
    Task<ILookup<long, ExpectedDeliverableName>> ReadMissingAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
