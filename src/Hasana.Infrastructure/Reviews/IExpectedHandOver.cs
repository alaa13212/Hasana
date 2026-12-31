using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Hands over the Expected deliverables of a task the caller may change and takes them back, within an open change holding the task.</summary>
internal interface IExpectedHandOver
{
    /// <summary>The Expected deliverable of <paramref name="task" /> with <paramref name="id" />, refused unless it may be handed over now; also refuses with <see cref="Refusal.UnknownExpectedDeliverable" />.</summary>
    Task<ExpectedDeliverable> RequireMissingAsync(TaskItem task, long id, CancellationToken cancellationToken);

    /// <summary>Hands <paramref name="item" /> over as <paramref name="attachment" />, refused unless its kind carries that.</summary>
    Task HandOverAsync(ExpectedDeliverable item, Attachment attachment, CancellationToken cancellationToken);

    /// <summary>Records that <paramref name="item" />, with its task and kind loaded, was handed over, and tells the asking side when it was the last one missing.</summary>
    Task FollowUpAsync(ExpectedDeliverable item, CancellationToken cancellationToken);

    /// <summary>Makes the Expected deliverables of <paramref name="task" /> handed over as <paramref name="attachment" /> missing again; refuses with <see cref="Refusal.ClosedTaskExpectedNotChanged" /> when there are any on a closed task.</summary>
    Task TakeBackAsync(TaskItem task, Attachment attachment, CancellationToken cancellationToken);
}
