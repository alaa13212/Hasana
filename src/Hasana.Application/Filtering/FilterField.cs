namespace Hasana.Application.Filtering;

/// <summary>What a filter condition looks at.</summary>
public enum FilterField
{
    /// <summary>The task's name.</summary>
    Name,

    /// <summary>The task's description.</summary>
    Description,

    /// <summary>The task's status.</summary>
    Status,

    /// <summary>The person the task is assigned to.</summary>
    Assignee,

    /// <summary>The team the task is assigned to.</summary>
    AssigneeTeam,

    /// <summary>The person who asked for the work.</summary>
    Requester,

    /// <summary>The people who follow the task.</summary>
    Follower,

    /// <summary>The people whose move is next.</summary>
    WhoMustAct,

    /// <summary>Where the task's Work review stands.</summary>
    ReviewState,

    /// <summary>The reviewers of the task's Work review.</summary>
    Reviewer,

    /// <summary>The number of the latest round of any of the task's reviews.</summary>
    RoundCount,

    /// <summary>The working days the task's Due date stood paused, all pauses together.</summary>
    ReviewWaitDays,

    /// <summary>How the Due date stands against the Requested date.</summary>
    DueVersusRequested,

    /// <summary>Whether the task is late, its wait on reviewers not counted.</summary>
    Late,

    /// <summary>Whether an Approve on the current round went stale and does not count.</summary>
    StaleApprovals,

    /// <summary>Whether some of the task's Expected deliverables are missing or all are delivered.</summary>
    ExpectedDeliverables,

    /// <summary>The team in whose Intake the task waits.</summary>
    Intake,

    /// <summary>The projects that list the task.</summary>
    Project,

    /// <summary>The section of a project the task sits in.</summary>
    Section,

    /// <summary>The task's tags.</summary>
    Tag,

    /// <summary>The Due date.</summary>
    DueDate,

    /// <summary>The Start date.</summary>
    StartDate,

    /// <summary>Whether the task repeats.</summary>
    Repeats,

    /// <summary>Whether a finish to start blocking task of the task is still open.</summary>
    Blocked,

    /// <summary>Whether an open task waits on the task by a finish to start dependency.</summary>
    Blocking,

    /// <summary>The Original due date.</summary>
    OriginalDueDate,

    /// <summary>The Requested date.</summary>
    RequestedDate,

    /// <summary>The day the task was created.</summary>
    CreatedOn,

    /// <summary>The day the task was completed.</summary>
    CompletedOn,

    /// <summary>How many times a person or a Rule pushed the Due date.</summary>
    PushCount,

    /// <summary>How many times a shift pushed the Due date.</summary>
    ShiftPushCount,

    /// <summary>The tasks related to the task.</summary>
    RelatedTo,

    /// <summary>A Custom field, named by its name and kind.</summary>
    CustomField,

    /// <summary>Whether the task is a Milestone.</summary>
    Milestone,

    /// <summary>The Forms that made the task or were filled in on it.</summary>
    Form,

    /// <summary>Whether the task is an Outside request.</summary>
    Outside,

    /// <summary>A project's kind: Delivery project or Backlog.</summary>
    ProjectKind,

    /// <summary>The team that owns a project.</summary>
    ProjectTeam,

    /// <summary>A Delivery project's start date.</summary>
    ProjectStartDate,

    /// <summary>A Delivery project's Target finish.</summary>
    TargetFinish,

    /// <summary>Whether a project is an open Delivery project past its Target finish.</summary>
    ProjectLate,

    /// <summary>Whether a project is completed; asked not to be, whether it is open.</summary>
    ProjectCompleted,

    /// <summary>A project's status, from its latest Status update; empty while it has none.</summary>
    ProjectStatus,

    /// <summary>A project's Project owner.</summary>
    ProjectOwner,

    /// <summary>A project's name.</summary>
    ProjectName,
}
