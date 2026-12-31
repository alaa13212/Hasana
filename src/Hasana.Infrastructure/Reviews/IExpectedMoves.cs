using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Moves the Expected deliverables of a task from one state to another or off the list, once the caller may, within an open change holding the task: records each move and tells whom it concerns. The items it takes have their task and kind loaded.</summary>
internal interface IExpectedMoves
{
    /// <summary>The Expected deliverable of <paramref name="task" /> with <paramref name="id" />, refused unless it may be handed over now; also refuses with <see cref="Refusal.UnknownExpectedDeliverable" />.</summary>
    Task<ExpectedDeliverable> RequireMissingAsync(TaskItem task, long id, CancellationToken cancellationToken);

    /// <summary>Hands <paramref name="item" /> over as <paramref name="work" />, refused unless its kind carries that, and tells the asking side when it was the last one missing.</summary>
    Task HandOverAsync(ExpectedDeliverable item, HandedWork work, CancellationToken cancellationToken);

    /// <summary>Makes <paramref name="item" />, handed over before, missing again.</summary>
    Task TakeBackAsync(ExpectedDeliverable item, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes missing again whatever was handed over as <paramref name="deleted" />, an attachment of a task that is being deleted, or as the files of the Deliverable whose round it is on;
    ///     refuses with <see cref="Refusal.ClosedTaskExpectedNotChanged" /> when there is any on a closed task.
    /// </summary>
    Task TakeBackAsync(Attachment deleted, CancellationToken cancellationToken);

    /// <summary>Marks <paramref name="item" /> Not needed for <paramref name="reason" /> and tells the asking side.</summary>
    Task MarkNotNeededAsync(ExpectedDeliverable item, string reason, CancellationToken cancellationToken);

    /// <summary>Makes <paramref name="item" />, marked Not needed before, missing again and tells the assignee.</summary>
    Task PutBackAsync(ExpectedDeliverable item, CancellationToken cancellationToken);

    /// <summary>Takes <paramref name="item" /> off the list and tells the assignee.</summary>
    Task RemoveAsync(ExpectedDeliverable item, CancellationToken cancellationToken);
}
