namespace Hasana.Domain.Inbox;

/// <summary>What a notice tells its recipient.</summary>
public enum NoticeKind
{
    /// <summary>The task was assigned to the recipient.</summary>
    Assigned,

    /// <summary>A comment on the task mentions the recipient.</summary>
    MentionedYou,

    /// <summary>A comment on the task mentions a team the recipient leads or dispatches.</summary>
    MentionedYourTeam,
}
