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
}
