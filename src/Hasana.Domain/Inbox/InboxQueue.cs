namespace Hasana.Domain.Inbox;

/// <summary>A queue of the Inbox that notices land in.</summary>
public enum InboxQueue
{
    /// <summary>Tasks assigned to the person.</summary>
    AssignedToMe,

    /// <summary>Tasks that landed in the Intake of a team the person leads or dispatches.</summary>
    TeamIntake,

    /// <summary>Work reviews and Decision requests waiting on the person.</summary>
    ReviewsForMe,

    /// <summary>Everything else that happened around the person, such as mentions and new agent connections.</summary>
    Activity,
}
