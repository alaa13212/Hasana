namespace Hasana.Domain.Inbox;

/// <summary>What a notice tells its recipient.</summary>
public enum NoticeKind
{
    /// <summary>The task was assigned to the recipient.</summary>
    Assigned,

    /// <summary>A comment on the task, or its description, mentions the recipient.</summary>
    MentionedYou,

    /// <summary>A comment on the task, or its description, mentions a team the recipient leads or dispatches.</summary>
    MentionedYourTeam,

    /// <summary>A task landed in the Intake of a team the recipient leads or dispatches.</summary>
    LandedInIntake,

    /// <summary>The recipient is asked to review the task, for a first round or a later one.</summary>
    ReviewRequested,

    /// <summary>A reviewer approved the recipient's work.</summary>
    ReviewApproved,

    /// <summary>A reviewer requested changes to the recipient's work.</summary>
    ReviewChangesRequested,

    /// <summary>A reviewer rejected the recipient's work.</summary>
    ReviewRejected,

    /// <summary>A reviewer commented on the recipient's work without deciding.</summary>
    ReviewCommented,

    /// <summary>The recipient, who asked for the task, is asked a question about it.</summary>
    QuestionAsked,

    /// <summary>The task the recipient asked for was declined.</summary>
    Declined,

    /// <summary>The task the recipient asked for was closed as a duplicate of another.</summary>
    MergedAsDuplicate,

    /// <summary>The recipient is asked to decide, for a first round or a later one.</summary>
    DecisionRequested,

    /// <summary>A decider picked an option or wrote the answer.</summary>
    DecisionMade,

    /// <summary>A decider asked for the question to be revised and asked again.</summary>
    DecisionRevisionAsked,

    /// <summary>A decider declined the proposal.</summary>
    ProposalDeclined,

    /// <summary>A client was connected as the recipient's agent.</summary>
    AgentConnected,

    /// <summary>Someone left a team the recipient leads or dispatches, or was deactivated, with open tasks assigned to them there.</summary>
    LeftTeam,

    /// <summary>The Due date on a task the recipient asked for was changed or set to differ from the Requested date.</summary>
    DueDateChanged,

    /// <summary>The Due date on a task of a team the recipient leads moved past the Requested date.</summary>
    DueDatePassedRequested,

    /// <summary>An item in the Intake of a team the recipient leads or dispatches passed the team's triage target.</summary>
    TriageTargetPassed,
}
