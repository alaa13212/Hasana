namespace Hasana.Domain.Inbox;

/// <summary>A queue of the Inbox that notices land in.</summary>
public enum InboxQueue
{
    /// <summary>Tasks assigned to the person.</summary>
    AssignedToMe,

    /// <summary>Tasks to hand out in a team the person leads or dispatches: those landing in its Intake, unrouted team reviews and Decision requests and the dates of those, those past their triage target, and those a departure left behind.</summary>
    TeamIntake,

    /// <summary>Work reviews and Decision requests waiting on the person.</summary>
    ReviewsForMe,

    /// <summary>Everything else that happened around the person, such as mentions, new agent connections and infected uploads of theirs.</summary>
    Activity,
}
