using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What a request for approval asks for the Expected deliverables of a task.</summary>
internal interface IExpectedAsks
{
    /// <summary>
    ///     What each of <paramref name="forms" /> asks for on <paramref name="task" />, in their order, with the kind, approver and Deliverable of the Expected deliverables they name
    ///     loaded. Refuses unless the caller may ask for each of those now, once, naming somebody else than the assignee, with what its kind carries.
    /// </summary>
    Task<IReadOnlyList<AskedDeliverable>> RequireAskedAsync(TaskItem task, IReadOnlyList<DeliverableForm> forms, CancellationToken cancellationToken);

    /// <summary>For the Expected deliverables of <paramref name="asked" />, each standing as the Deliverable whose round was just asked for, records on <paramref name="task" /> each approver somebody else was asked in place of.</summary>
    Task BeginAsync(TaskItem task, IReadOnlyList<(ExpectedDeliverable Item, Deliverable Deliverable)> asked, CancellationToken cancellationToken);

    /// <summary>The person or team that would approve each of <paramref name="items" /> of <paramref name="task" /> were it handed over now, without those that nobody in particular would.</summary>
    Task<IReadOnlyDictionary<ExpectedDeliverable, ExpectedApproverView>> FindApproversAsync(TaskItem task, IReadOnlyCollection<ExpectedDeliverable> items, CancellationToken cancellationToken);
}
