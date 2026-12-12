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
}
