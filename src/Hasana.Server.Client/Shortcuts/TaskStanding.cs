using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Shortcuts;

/// <summary>A task, whom it can go to and the person who looks at it, by which the pane and Shortcuts tell what that person may do.</summary>
public sealed record TaskStanding(TaskDetail Task, AssigneeCandidates Candidates, long? PersonId)
{
    /// <summary>The person as a choice of assignee; null when the task cannot be theirs.</summary>
    public AssigneeChoice? OwnChoice => Candidates.ChoicesFor(Task, PersonId).FirstOrDefault(choice => choice is { } offered && offered.PersonId == PersonId);

    /// <summary>Whether the task moves between open and Done by hand: it has no review and is not on the review path.</summary>
    public bool IsOnSimplePath => Task.Review is null && !Task.Status.IsOnReviewPath();

    /// <summary>Whether the person may complete the task, or take it back to To do.</summary>
    public bool CanComplete => Task.CanEdit && IsOnSimplePath;

    /// <summary>Whether the person may say that work on the task has begun.</summary>
    public bool CanStart => Task is { CanEdit: true, Review: null, Status: WorkStatus.ToDo };

    /// <summary>Whether the person may say that work on the task has not begun after all.</summary>
    public bool CanStop => Task is { CanEdit: true, Review: null, Status: WorkStatus.InProgress };

    /// <summary>The id of the first deliverable that waits for the person's verdict; null for none.</summary>
    public long? AnswerableDeliverableId => Task.Review?.Deliverables.FirstOrDefault(deliverable => deliverable.CanAnswer)?.Id;

    /// <summary>The id of the first Decision request that waits for the person's decision; null for none.</summary>
    public long? AnswerableDecisionId => (Task.DecisionRequests ?? []).FirstOrDefault(decision => decision is { IsOpen: true, IsWaiting: true, CanAnswer: true })?.Id;

    /// <summary>The status that completes the task, or takes a completed one back.</summary>
    public WorkStatus NextStatus => Task.Status.IsClosed() ? WorkStatus.ToDo : WorkStatus.Done;

    /// <summary>What stops the person from completing or reopening a task they may change: its review or a decision; null for neither.</summary>
    public Refusal? HeldByReview => !Task.CanEdit || IsOnSimplePath ? null : Task.Status.IsClosed() ? Refusal.ClosedByReviewNotReopened : Refusal.ReviewOrDecisionOpen;

    /// <summary>Whether the task is assigned to the person.</summary>
    public bool IsOwn => Task.Assignee is { } assignee && assignee.Id == PersonId;

    /// <summary>Whether the person may make the task theirs, by claiming it or by assigning it to themselves.</summary>
    public bool CanTakeOn => Task.Triage.CanClaim || (Task.CanAssign && !IsOwn && OwnChoice is not null);

    /// <summary>Whether the person may hand the task off to another team.</summary>
    public bool CanHandOff => Task.CanReturn && Candidates.Destinations.Any(destination => destination.Id != Task.AssigneeTeam?.Id);
}
