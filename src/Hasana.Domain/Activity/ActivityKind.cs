namespace Hasana.Domain.Activity;

/// <summary>What a task's activity entry records.</summary>
public enum ActivityKind
{
    /// <summary>The task was added.</summary>
    Created,

    /// <summary>The name changed, from and to.</summary>
    Renamed,

    /// <summary>The description changed.</summary>
    DescriptionChanged,

    /// <summary>The status changed, from and to.</summary>
    StatusChanged,

    /// <summary>The task was assigned to the person with the target id.</summary>
    Assigned,

    /// <summary>A subtask was added, with the target id and its name as the to value.</summary>
    SubtaskAdded,

    /// <summary>A subtask was moved to another place among its siblings, with the target id and its name as the to value.</summary>
    SubtaskMoved,

    /// <summary>A section was added among the subtasks, with its name as the to value.</summary>
    SubtaskSectionAdded,

    /// <summary>A section of the subtasks was renamed, from and to.</summary>
    SubtaskSectionRenamed,

    /// <summary>A section of the subtasks was moved to another place, with its name as the to value.</summary>
    SubtaskSectionMoved,

    /// <summary>A section of the subtasks was removed, with its name as the from value.</summary>
    SubtaskSectionRemoved,

    /// <summary>A subtask moved to another section, with its name as the from value, the section's name as the to value (none for no section) and the subtask's id as the target id.</summary>
    SubtaskSectioned,

    /// <summary>A custom field's value was set, with the field's name as the from value, the value as the to value, the value it replaced, if any, and the field's id as the target id.</summary>
    FieldSet,

    /// <summary>A custom field's value was cleared, with the field's name as the from value and the field's id as the target id.</summary>
    FieldCleared,

    /// <summary>A tag was added, with its name as the to value and its id as the target id.</summary>
    TagAdded,

    /// <summary>A tag was removed, with its name as the from value and its id as the target id.</summary>
    TagRemoved,

    /// <summary>The task was added to a project, with the project's name as the to value and its id as the target id.</summary>
    HomeAdded,

    /// <summary>The task was taken out of a project, with the project's name as the from value and its id as the target id.</summary>
    HomeRemoved,

    /// <summary>The task moved to another section or place in a project, with the project's name as the from value, the section's name as the to value (none for no section) and the project's id as the target id.</summary>
    HomeMoved,

    /// <summary>The task was sent to a team's Intake, with the team's name as the to value and its id as the target id.</summary>
    AssignedToTeam,

    /// <summary>The assignee returned the task to their team's Intake, with their note as the to value and the team's id as the target id.</summary>
    ReturnedToIntake,

    /// <summary>The reviewers or the approval rule of the task's review changed.</summary>
    ReviewChanged,

    /// <summary>The pending round of the task's review was cancelled.</summary>
    ReviewCancelled,

    /// <summary>An Intake item moved to another team's Intake, from the one team's name to the other's, with the new team's id as the target id.</summary>
    Forwarded,

    /// <summary>The Requester of an Intake item was asked a question.</summary>
    AskedRequester,

    /// <summary>The task was declined from an Intake, with the reason as the to value.</summary>
    Declined,

    /// <summary>The task was merged as a duplicate into another, with that task's name as the to value and its id as the target id.</summary>
    MergedInto,

    /// <summary>A duplicate was merged into the task, with that task's name as the to value and its id as the target id.</summary>
    MergedFrom,

    /// <summary>The assignee handed the task off, from their team's name to the other's, with the new team's id as the target id.</summary>
    HandedOff,

    /// <summary>A waiting Decision request changed, with its question as the to value.</summary>
    DecisionChanged,

    /// <summary>A Decision request was withdrawn, with its question as the to value.</summary>
    DecisionWithdrawn,

    /// <summary>An attachment was put on the task, with its name as the to value.</summary>
    AttachmentAdded,

    /// <summary>An attachment was taken off the task, with its name as the from value.</summary>
    AttachmentRemoved,

    /// <summary>An attachment was put on a round of a review, with its name as the to value.</summary>
    ReviewAttachmentAdded,

    /// <summary>An attachment was taken off a round of a review, with its name as the from value.</summary>
    ReviewAttachmentRemoved,

    /// <summary>The Requested date changed, from and to ISO dates.</summary>
    RequestedDateChanged,

    /// <summary>The Due date changed, from and to ISO dates, with an optional reason.</summary>
    DueDateChanged,

    /// <summary>A team review was routed to a reviewer, from the team's name, to the deliverable's name, with the reviewer's id as the target id.</summary>
    ReviewRouted,

    /// <summary>A team Decision request was routed to a decider, from the team's name, to the question, with the decider's id as the target id.</summary>
    DecisionRouted,

    /// <summary>A reviewer handed a deliverable review to a teammate, to the deliverable's name, with the new reviewer's id as the target id.</summary>
    ReviewHanded,

    /// <summary>A reviewer declined to review a deliverable, from the deliverable's name, with their reason as the to value.</summary>
    ReviewDeclined,

    /// <summary>The task was deleted.</summary>
    TaskDeleted,

    /// <summary>The task was restored.</summary>
    TaskRestored,

    /// <summary>A subtask was deleted, with its name as the from value and its id as the target id.</summary>
    SubtaskDeleted,

    /// <summary>A subtask was restored, with its name as the to value and its id as the target id.</summary>
    SubtaskRestored,

    /// <summary>A deleted attachment of the task was restored, with its name as the to value.</summary>
    AttachmentRestored,

    /// <summary>A deleted attachment of a round of a review was restored, with its name as the to value.</summary>
    ReviewAttachmentRestored,

    /// <summary>The Due date moved out by the time the task waited on reviewers or a decider, from and to ISO dates.</summary>
    DueDateExtended,

    /// <summary>The task returned on an approval to the person who handed it off, with the target id.</summary>
    ReturnedOnApproval,

    /// <summary>The task returned on an approval to the Intake of the team it was handed off from, with the team's name as the to value and its id as the target id.</summary>
    ReturnedOnApprovalToIntake,

    /// <summary>The task was brought in from Asana by an import.</summary>
    ImportedFromAsana,

    /// <summary>The Start date changed, from and to ISO dates.</summary>
    StartDateChanged,

    /// <summary>The task, now blocked, was made to wait on a blocking task: the dependency's type as the from value, the other task's name as the to value (null for one the reader may not read) and its id as the target id.</summary>
    BlockingTaskAdded,

    /// <summary>The type of a dependency on a blocking task changed, in the values of <see cref="BlockingTaskAdded" /> with the new type.</summary>
    BlockingTaskTypeChanged,

    /// <summary>The task no longer waits on a blocking task, in the values of <see cref="BlockingTaskAdded" /> with the removed type.</summary>
    BlockingTaskRemoved,

    /// <summary>A blocked task was made to wait on the task: the dependency's type as the from value, the other task's name as the to value (null for one the reader may not read) and its id as the target id.</summary>
    BlockedTaskAdded,

    /// <summary>The type of a dependency of a blocked task on the task changed, in the values of <see cref="BlockedTaskAdded" /> with the new type.</summary>
    BlockedTaskTypeChanged,

    /// <summary>A blocked task no longer waits on the task, in the values of <see cref="BlockedTaskAdded" /> with the removed type.</summary>
    BlockedTaskRemoved,

    /// <summary>A task was related to this one, with that task's name as the to value and its id as the target id.</summary>
    RelatedTaskAdded,

    /// <summary>A task stopped being related to this one, with that task's name as the to value and its id as the target id.</summary>
    RelatedTaskRemoved,

    /// <summary>The Repeat was set or changed, from the kind it had (none when it was set) to the kind it has.</summary>
    RepeatChanged,

    /// <summary>The Repeat was stopped.</summary>
    RepeatStopped,

    /// <summary>The task was made by the Repeat of an earlier task, with that task's name as the to value and its id as the target id.</summary>
    CreatedByRepeat,

    /// <summary>The task's completion made its next copy, with the copy's name as the to value and its id as the target id.</summary>
    NextCopyCreated,

    /// <summary>A Recorded decision was made to link the task, with what it decided as the to value and its project's id as the target id.</summary>
    RecordedDecisionLinked,

    /// <summary>A shift moved the Due date, from and to ISO dates, with the task moved by hand or by a Rule at the head of the chain of dependencies that shifted it: its name as the reason (null for one the reader may not read) and its id as the target id.</summary>
    DueDateShifted,

    /// <summary>A shift moved the Due date because the task now waits on a blocking task, from and to ISO dates, with that task as in <see cref="DueDateShifted" />.</summary>
    DueDateShiftedByLink,

    /// <summary>The task was marked a Milestone.</summary>
    MilestoneMarked,

    /// <summary>The task stopped being a Milestone.</summary>
    MilestoneUnmarked,

    /// <summary>The Milestone's plain date was set, moved or cleared, from and to ISO dates.</summary>
    MilestoneDateChanged,

    /// <summary>The task was made through a Form, with the Form's name as the to value and its id as the target id.</summary>
    CreatedThroughForm,

    /// <summary>A Wizard round was added, with its title as the to value.</summary>
    WizardRoundAdded,

    /// <summary>A person was asked to answer a Wizard round, with its title as the to value and the person's id as the target id.</summary>
    WizardRoundAsked,

    /// <summary>A person is no longer asked to answer a Wizard round, with its title as the from value and the person's id as the target id.</summary>
    WizardRoundAskWithdrawn,

    /// <summary>A Wizard round was closed by hand, with its title as the to value.</summary>
    WizardRoundClosed,

    /// <summary>A Wizard round closed by hand was reopened, with its title as the to value.</summary>
    WizardRoundReopened,

    /// <summary>Someone finished a Wizard round, for the first time or after a change, with its title as the to value.</summary>
    WizardRoundFinished,

    /// <summary>A Form was filled in on the task, with the Form's name as the to value and its id as the target id.</summary>
    FormFilledIn,

    /// <summary>The Due date moved back to where it was before a pause ended, or nearer to it, by a change of the verdict that ended it, from and to ISO dates.</summary>
    DueDatePutBack,

    /// <summary>An Expected deliverable was added, with its name as the to value, or what its built-in kind carries as the from value when neither it nor the kind has a name.</summary>
    ExpectedDeliverableAdded,

    /// <summary>An Expected deliverable was changed, with the values of <see cref="ExpectedDeliverableAdded" />.</summary>
    ExpectedDeliverableChanged,

    /// <summary>An Expected deliverable was removed, with the values of <see cref="ExpectedDeliverableAdded" />.</summary>
    ExpectedDeliverableRemoved,

    /// <summary>An Expected deliverable was handed over, with the values of <see cref="ExpectedDeliverableAdded" />.</summary>
    ExpectedDeliverableHandedOver,

    /// <summary>An Expected deliverable that was handed over was taken back, with the values of <see cref="ExpectedDeliverableAdded" />.</summary>
    ExpectedDeliverableTakenBack,

    /// <summary>An Expected deliverable was marked Not needed, with the values of <see cref="ExpectedDeliverableAdded" /> and the reason given.</summary>
    ExpectedDeliverableNotNeeded,

    /// <summary>An Expected deliverable marked Not needed was put back, with the values of <see cref="ExpectedDeliverableAdded" />.</summary>
    ExpectedDeliverablePutBack,

    /// <summary>The review of an Expected deliverable approved it, with the values of <see cref="ExpectedDeliverableAdded" />.</summary>
    ExpectedDeliverableApproved,

    /// <summary>An Expected deliverable whose review had it in review or delivered is missing again, with the values of <see cref="ExpectedDeliverableAdded" />.</summary>
    ExpectedDeliverableMissing,

    /// <summary>Somebody else than named was asked to approve an Expected deliverable, with the values of <see cref="ExpectedDeliverableAdded" /> and the name of whoever was named as the reason.</summary>
    ExpectedApproverReplaced,

    /// <summary>An Expected deliverable is missing again after malware was found in the file it was handed over as, with the values of <see cref="ExpectedDeliverableAdded" /> and the name of the file as the reason.</summary>
    ExpectedDeliverableInfected,
}
