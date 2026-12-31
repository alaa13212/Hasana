using Hasana.Application.Appreciations;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Application.Tasks;

/// <summary>What a task's pane shows besides what the task itself holds.</summary>
public sealed record TaskDetailReadout
{
    /// <summary>The caller, and whether they may change the task.</summary>
    public required TaskChanger Caller { get; init; }

    /// <summary>The caller's rights in the task's assigning team.</summary>
    public required TeamRights TeamRights { get; init; }

    /// <summary>The description as the editor shows it to the caller.</summary>
    public required string Description { get; init; }

    public required string DescriptionHtml { get; init; }

    public required IReadOnlyList<SectionView> SubtaskSections { get; init; }

    public required bool CanAssign { get; init; }

    /// <summary>The projects the task lives in that the caller may read.</summary>
    public required IReadOnlyList<TaskHomeView> Homes { get; init; }

    public required IReadOnlyList<TaskFieldView> Fields { get; init; }

    public required IReadOnlyList<TagSummary> Tags { get; init; }

    public required IReadOnlyList<PersonSummary> Followers { get; init; }

    public required bool CanAddToProject { get; init; }

    public required TaskDependencies Dependencies { get; init; }

    public required WorkReviewView? Review { get; init; }

    /// <summary>Whether the reviewed task offers the caller a Review type of a Work review that does not wait already.</summary>
    public required bool HasReviewTypeLeft { get; init; }

    public required TriageRights Triage { get; init; }

    public required IReadOnlyList<DecisionRequestView> DecisionRequests { get; init; }

    public required IReadOnlyList<AttachmentView> Attachments { get; init; }

    /// <summary>Whether the open task's assignee is not in its team or is deactivated.</summary>
    public required bool IsToReassign { get; init; }

    public required bool IsLate { get; init; }

    public required bool CanDelete { get; init; }

    /// <summary>The pause of the Due date; null while it runs.</summary>
    public required DuePauseView? Pause { get; init; }

    public required RelatedTasksView? RelatedTasks { get; init; }

    /// <summary>Whether the task is a copy a repeating task made that waits in an Intake.</summary>
    public required bool IsRepeatCopyInIntake { get; init; }

    /// <summary>The note the assignee returned the task to the Intake with; null when it is in none or nobody returned it since it was last assigned.</summary>
    public required string? ReturnNote { get; init; }

    public required bool CanFollow { get; init; }

    /// <summary>Whether the caller works on the projects of the owning team.</summary>
    public required bool CanDuplicate { get; init; }

    public required LikesView Likes { get; init; }

    public required ExpectedDeliverablesView Expected { get; init; }

    /// <summary>Why the task is not completed by hand, or taken back to To do once it is closed; null when it is.</summary>
    public required Refusal? CompletionRefusal { get; init; }

    public required AppreciationsView Appreciations { get; init; }
}
