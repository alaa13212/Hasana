using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>An Expected deliverable that was handed over or approved: the id of the person who handed it over, null when nobody did, and the ids of those not told of it.</summary>
internal readonly record struct ExpectedArrival(long? ById, IReadOnlyCollection<long> UntoldIds)
{
    /// <summary>The ids of those <paramref name="transition" /> of <paramref name="task" /> tells more: its Requester that it is completed, and whom it returns to.</summary>
    public static long[] HearingMore(TaskItem task, ReviewTransition transition) =>
        new[] { transition.IsCompletionOf(task) ? task.RequesterId : null, transition.Return?.PersonId }.OfType<long>().ToArray();
}
