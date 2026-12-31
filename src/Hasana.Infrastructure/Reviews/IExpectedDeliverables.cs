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

    /// <summary>The ids of the attachments of <paramref name="task" /> that nobody may take off now, for what was handed over as them.</summary>
    Task<IReadOnlySet<long>> ReadFixedAttachmentIdsAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The ids of the people who ask for the work of <paramref name="task" />, the leads and Dispatchers of its team not among them.</summary>
    Task<IReadOnlySet<long>> ReadAskingPersonIdsAsync(TaskItem task, CancellationToken cancellationToken);
}
