using Hasana.Domain.Activity;

namespace Hasana.Domain.Extensions;

public static class ActivityKindExtensions
{
    /// <summary>The kinds of entry that say a task was made, and by whom.</summary>
    public static readonly IReadOnlyList<ActivityKind> CREATION_KINDS = [ActivityKind.Created, ActivityKind.CreatedByRepeat, ActivityKind.CreatedThroughForm];

    /// <summary>The kinds of entry that give a task to the person who is their target.</summary>
    public static readonly IReadOnlyList<ActivityKind> GIVING_KINDS = [ActivityKind.Assigned, ActivityKind.ReturnedOnApproval];

    /// <summary>The kinds of entry whose <see cref="Target" /> is a person.</summary>
    public static readonly IReadOnlyList<ActivityKind> PERSON_KINDS = Enum.GetValues<ActivityKind>().Where(kind => kind.Target() == ActivityTarget.Person).ToArray();

    /// <summary>The kinds of entry that brought a task to Hasana with the assignee and team it already had.</summary>
    public static readonly IReadOnlyList<ActivityKind> ARRIVAL_KINDS = [ActivityKind.CreatedByRepeat, ActivityKind.ImportedFromAsana];

    /// <summary>The kinds of entry after which a task may be with another person or team, or with nobody.</summary>
    public static readonly IReadOnlyList<ActivityKind> PLACING_KINDS =
    [
        .. GIVING_KINDS, .. ARRIVAL_KINDS, ActivityKind.AssignedToTeam, ActivityKind.Forwarded, ActivityKind.HandedOff, ActivityKind.ReturnedToIntake, ActivityKind.ReturnedOnApprovalToIntake,
    ];

    /// <summary>The kinds of entry after which a task with a team and nobody waits in that team's Intake.</summary>
    public static readonly IReadOnlyList<ActivityKind> INTAKE_KINDS = PLACING_KINDS.Except(GIVING_KINDS).ToArray();

    /// <summary>The kinds of entry that say where a task stands and that no step of a review or decision says already, a change of its status aside.</summary>
    public static readonly IReadOnlyList<ActivityKind> MAIN_KINDS =
    [
        ActivityKind.Created, ActivityKind.CreatedByRepeat, ActivityKind.CreatedThroughForm, ActivityKind.FormFilledIn, ActivityKind.Assigned, ActivityKind.AssignedToTeam, ActivityKind.Forwarded,
        ActivityKind.HandedOff, ActivityKind.ReturnedToIntake, ActivityKind.ReturnedOnApproval, ActivityKind.ReturnedOnApprovalToIntake, ActivityKind.Declined, ActivityKind.TaskDeleted,
        ActivityKind.TaskRestored, ActivityKind.MergedInto, ActivityKind.ReviewCancelled, ActivityKind.DecisionWithdrawn,
    ];

    /// <summary>The kinds of entry that are part of a review's back-and-forth.</summary>
    public static readonly IReadOnlyList<ActivityKind> REVIEW_KINDS =
    [
        ActivityKind.ReviewChanged, ActivityKind.ReviewCancelled, ActivityKind.ReviewRouted, ActivityKind.DecisionRouted, ActivityKind.ReviewHanded, ActivityKind.ReviewDeclined,
        ActivityKind.DecisionChanged, ActivityKind.DecisionWithdrawn, ActivityKind.ReviewAttachmentAdded, ActivityKind.ReviewAttachmentRemoved, ActivityKind.ReviewAttachmentRestored,
    ];

    /// <summary>What item an activity entry of this kind names.</summary>
    public static ActivityTarget Target(this ActivityKind kind) => kind switch
    {
        ActivityKind.Created => ActivityTarget.Task,
        ActivityKind.Renamed => ActivityTarget.Task,
        ActivityKind.DescriptionChanged => ActivityTarget.Task,
        ActivityKind.StatusChanged => ActivityTarget.Task,
        ActivityKind.Assigned => ActivityTarget.Person,
        ActivityKind.SubtaskAdded => ActivityTarget.Subtask,
        ActivityKind.SubtaskMoved => ActivityTarget.Subtask,
        ActivityKind.SubtaskSectionAdded => ActivityTarget.Task,
        ActivityKind.SubtaskSectionRenamed => ActivityTarget.Task,
        ActivityKind.SubtaskSectionMoved => ActivityTarget.Task,
        ActivityKind.SubtaskSectionRemoved => ActivityTarget.Task,
        ActivityKind.SubtaskSectioned => ActivityTarget.Subtask,
        ActivityKind.FieldSet => ActivityTarget.CustomField,
        ActivityKind.FieldCleared => ActivityTarget.CustomField,
        ActivityKind.TagAdded => ActivityTarget.Tag,
        ActivityKind.TagRemoved => ActivityTarget.Tag,
        ActivityKind.HomeAdded => ActivityTarget.Project,
        ActivityKind.HomeRemoved => ActivityTarget.Project,
        ActivityKind.HomeMoved => ActivityTarget.Project,
        ActivityKind.AssignedToTeam => ActivityTarget.Team,
        ActivityKind.ReturnedToIntake => ActivityTarget.Team,
        ActivityKind.ReviewChanged => ActivityTarget.Task,
        ActivityKind.ReviewCancelled => ActivityTarget.Task,
        ActivityKind.Forwarded => ActivityTarget.Team,
        ActivityKind.AskedRequester => ActivityTarget.Task,
        ActivityKind.Declined => ActivityTarget.Task,
        ActivityKind.MergedInto => ActivityTarget.RelatedTask,
        ActivityKind.MergedFrom => ActivityTarget.RelatedTask,
        ActivityKind.HandedOff => ActivityTarget.Team,
        ActivityKind.DecisionChanged => ActivityTarget.Task,
        ActivityKind.DecisionWithdrawn => ActivityTarget.Task,
        ActivityKind.AttachmentAdded => ActivityTarget.Task,
        ActivityKind.AttachmentRemoved => ActivityTarget.Task,
        ActivityKind.ReviewAttachmentAdded => ActivityTarget.Task,
        ActivityKind.ReviewAttachmentRemoved => ActivityTarget.Task,
        ActivityKind.RequestedDateChanged => ActivityTarget.Task,
        ActivityKind.DueDateChanged => ActivityTarget.Task,
        ActivityKind.ReviewRouted => ActivityTarget.Person,
        ActivityKind.DecisionRouted => ActivityTarget.Person,
        ActivityKind.ReviewHanded => ActivityTarget.Person,
        ActivityKind.ReviewDeclined => ActivityTarget.Task,
        ActivityKind.TaskDeleted => ActivityTarget.Task,
        ActivityKind.TaskRestored => ActivityTarget.Task,
        ActivityKind.SubtaskDeleted => ActivityTarget.Subtask,
        ActivityKind.SubtaskRestored => ActivityTarget.Subtask,
        ActivityKind.AttachmentRestored => ActivityTarget.Task,
        ActivityKind.ReviewAttachmentRestored => ActivityTarget.Task,
        ActivityKind.DueDateExtended => ActivityTarget.Task,
        ActivityKind.DueDatePutBack => ActivityTarget.Task,
        ActivityKind.ExpectedDeliverableAdded or ActivityKind.ExpectedDeliverableChanged or ActivityKind.ExpectedDeliverableRemoved
            or ActivityKind.ExpectedDeliverableHandedOver or ActivityKind.ExpectedDeliverableTakenBack or ActivityKind.ExpectedDeliverableNotNeeded or ActivityKind.ExpectedDeliverablePutBack
            or ActivityKind.ExpectedDeliverableApproved or ActivityKind.ExpectedDeliverableMissing or ActivityKind.ExpectedApproverReplaced
            or ActivityKind.ExpectedDeliverableInfected => ActivityTarget.Task,
        ActivityKind.ReturnedOnApproval => ActivityTarget.Person,
        ActivityKind.ReturnedOnApprovalToIntake => ActivityTarget.Team,
        ActivityKind.ImportedFromAsana => ActivityTarget.Task,
        ActivityKind.StartDateChanged => ActivityTarget.Task,
        ActivityKind.BlockingTaskAdded or ActivityKind.BlockingTaskTypeChanged or ActivityKind.BlockingTaskRemoved
            or ActivityKind.BlockedTaskAdded or ActivityKind.BlockedTaskTypeChanged or ActivityKind.BlockedTaskRemoved => ActivityTarget.RelatedTask,
        ActivityKind.RelatedTaskAdded => ActivityTarget.RelatedTask,
        ActivityKind.RelatedTaskRemoved => ActivityTarget.RelatedTask,
        ActivityKind.RepeatChanged => ActivityTarget.Task,
        ActivityKind.RepeatStopped => ActivityTarget.Task,
        ActivityKind.CreatedByRepeat => ActivityTarget.RelatedTask,
        ActivityKind.NextCopyCreated => ActivityTarget.RelatedTask,
        ActivityKind.RecordedDecisionLinked => ActivityTarget.Project,
        ActivityKind.DueDateShifted => ActivityTarget.ReasonTask,
        ActivityKind.DueDateShiftedByLink => ActivityTarget.ReasonTask,
        ActivityKind.MilestoneMarked or ActivityKind.MilestoneUnmarked or ActivityKind.MilestoneDateChanged => ActivityTarget.Task,
        ActivityKind.CreatedThroughForm or ActivityKind.FormFilledIn => ActivityTarget.Form,
        ActivityKind.WizardRoundAsked or ActivityKind.WizardRoundAskWithdrawn => ActivityTarget.Person,
        ActivityKind.WizardRoundAdded or ActivityKind.WizardRoundClosed or ActivityKind.WizardRoundReopened or ActivityKind.WizardRoundFinished => ActivityTarget.Task,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, $"ActivityKind {kind} has no declared target.")
    };
}
