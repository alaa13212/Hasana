namespace Hasana.Domain.Inbox;

/// <summary>A queue of the Inbox that notices land in.</summary>
public enum InboxQueue
{
    /// <summary>Tasks assigned to the person.</summary>
    AssignedToMe,

    /// <summary>Everything else that happened around the person, such as mentions.</summary>
    Activity,
}
