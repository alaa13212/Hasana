using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

public static class WorkStatusExtensions
{
    /// <summary>Whether the status closes a task: Done, Approved or Rejected.</summary>
    public static bool IsClosed(this WorkStatus status) => status is WorkStatus.Done or WorkStatus.Approved or WorkStatus.Rejected;

    /// <summary>Whether moving a task to the status starts or completes it: In progress or Done.</summary>
    public static bool StartsOrCompletes(this WorkStatus status) => status is WorkStatus.InProgress or WorkStatus.Done;

    /// <summary>Whether only its review gives a reviewed task the status: In review, Changes requested, Review rejected or Approved.</summary>
    public static bool IsSetByReview(this WorkStatus status) =>
        status is WorkStatus.InReview or WorkStatus.ChangesRequested or WorkStatus.ReviewRejected or WorkStatus.Approved;

    /// <summary>Whether a task in the status is on the review path, where it can go many ways, and not on the simple one between open and Done.</summary>
    public static bool IsOnReviewPath(this WorkStatus status) => status is not (WorkStatus.ToDo or WorkStatus.InProgress or WorkStatus.Done);
}
