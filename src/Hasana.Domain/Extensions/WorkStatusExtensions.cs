using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

public static class WorkStatusExtensions
{
    /// <summary>The names of the statuses that close a task, as its activity keeps them.</summary>
    public static readonly string[] CLOSED_NAMES = Enum.GetValues<WorkStatus>().Where(status => status.IsClosed()).Select(status => status.ToString()).ToArray();

    /// <summary>The names of the statuses that complete a task, as its activity keeps them.</summary>
    public static readonly string[] REACHED_NAMES = Enum.GetValues<WorkStatus>().Where(status => status.IsReached()).Select(status => status.ToString()).ToArray();

    /// <summary>Whether the status closes a task: Done, Approved or Rejected.</summary>
    public static bool IsClosed(this WorkStatus status) => status is WorkStatus.Done or WorkStatus.Approved or WorkStatus.Rejected;

    /// <summary>Whether a task in the status is completed, and a Milestone reached: Done, by hand, or Approved, by its Work review.</summary>
    public static bool IsReached(this WorkStatus status) => status is WorkStatus.Done or WorkStatus.Approved;

    /// <summary>Whether moving a task to the status starts or completes it: In progress or Done.</summary>
    public static bool StartsOrCompletes(this WorkStatus status) => status is WorkStatus.InProgress or WorkStatus.Done;

    /// <summary>The status that completes a task by hand, or takes a closed one back: Done, or To do.</summary>
    public static WorkStatus NextByHand(this WorkStatus status) => status.IsClosed() ? WorkStatus.ToDo : WorkStatus.Done;

    /// <summary>Whether a task in the status is on the review path, where it can go many ways, and not on the simple one between open and Done.</summary>
    public static bool IsOnReviewPath(this WorkStatus status) => status is not (WorkStatus.ToDo or WorkStatus.InProgress or WorkStatus.Done);

    /// <summary>The Review type's name <paramref name="typeName" /> when the status waits for a review or a decision; null otherwise.</summary>
    public static string? TypeNameShown(this WorkStatus status, string? typeName) => status is WorkStatus.InReview or WorkStatus.AwaitingDecision ? typeName : null;
}
