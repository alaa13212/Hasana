namespace Hasana.Server.Client.Pages;

/// <summary>A page of the Inbox: one of its queues, or the items put away.</summary>
public enum InboxView
{
    AssignedToMe,

    TeamIntake,

    ReviewsForMe,

    WaitingOnOthers,

    Activity,

    Snoozed,

    Archived,
}
