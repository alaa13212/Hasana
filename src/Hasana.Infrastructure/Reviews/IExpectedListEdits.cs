using Hasana.Application.Refusals;
using Hasana.Application.Reviews;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Changes the Expected deliverables of a task, several at once, as the caller may in the app.</summary>
internal interface IExpectedListEdits
{
    /// <summary>
    ///     Makes all of <paramref name="asked" /> as one change, refused as <see cref="IExpectedDeliverableService.SaveAsync" /> and <see cref="IExpectedDeliverableService.RemoveAsync" /> are, with
    ///     <see cref="Refusal.ExpectedDeliverableLimitReached" /> when it leaves more than the limit; what follows from it, notices included, comes once. Answers the ids of the items added, in the order of their forms.
    /// </summary>
    Task<IReadOnlyList<long>> EditAsync(AskedListEdit asked, CancellationToken cancellationToken);
}

/// <summary>What the caller asks of the Expected deliverables of the task with <paramref name="TaskId" />: a form for each to add or change, and the ids of those to take off.</summary>
internal sealed record AskedListEdit(long TaskId, IReadOnlyList<ExpectedDeliverableForm> Forms, IReadOnlyList<long> RemovedIds);
