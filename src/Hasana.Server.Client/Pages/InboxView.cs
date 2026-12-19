namespace Hasana.Server.Client.Pages;

/// <summary>A page of the Inbox: every queue at once, one of its queues, the Intakes the person triages, or the items put away.</summary>
public enum InboxView
{
    All,

    AssignedToMe,

    TeamIntake,

    ReviewsForMe,

    WaitingOnOthers,

    Activity,

    Intake,

    Snoozed,

    Archived,
}
