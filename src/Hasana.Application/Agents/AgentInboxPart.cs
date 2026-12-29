namespace Hasana.Application.Agents;

/// <summary>The part of the Inbox an agent lists: one of its queues, or the items put away.</summary>
public enum AgentInboxPart
{
    AssignedToMe,

    TeamIntake,

    ReviewsForMe,

    WaitingOnOthers,

    Activity,

    Snoozed,

    Archived,
}
