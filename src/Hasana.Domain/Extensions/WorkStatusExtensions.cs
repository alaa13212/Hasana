using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

public static class WorkStatusExtensions
{
    /// <summary>Whether the status closes a task: Done, Approved or Rejected.</summary>
    public static bool IsClosed(this WorkStatus status) => status is WorkStatus.Done or WorkStatus.Approved or WorkStatus.Rejected;

    /// <summary>Whether only its review gives a reviewed task the status: In review, Changes requested, Review rejected or Approved.</summary>
    public static bool IsSetByReview(this WorkStatus status) =>
        status is WorkStatus.InReview or WorkStatus.ChangesRequested or WorkStatus.ReviewRejected or WorkStatus.Approved;

    /// <summary>Whether a task in the status is on the review path, where it can go many ways, and not on the simple one between open and Done.</summary>
    public static bool IsOnReviewPath(this WorkStatus status) => status is not (WorkStatus.ToDo or WorkStatus.InProgress or WorkStatus.Done);

    /// <summary>Whether a person may set the status by hand: To do, In progress or Done. The others follow from a review, a decision or the task's closing.</summary>
    public static bool IsSetByHand(this WorkStatus status) => status is WorkStatus.ToDo or WorkStatus.InProgress or WorkStatus.Done;
}
