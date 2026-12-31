using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reviews;

/// <summary>A change to Expected deliverables of a task: how each stood before it, and the status the task's reviews gave the task then.</summary>
public readonly record struct ExpectedChange(IReadOnlyList<ExpectedStanding> Before, WorkStatus Status)
{
    /// <summary>A change to <paramref name="items" />, not made yet, of the task whose reviews stand as <paramref name="reviews" /> says.</summary>
    public static ExpectedChange Of(TaskReviewState reviews, IReadOnlyList<ExpectedDeliverable> items) => new(items.Select(ExpectedStanding.Of).ToList(), reviews.Status);
}
