namespace Hasana.Domain.Inbox;

/// <summary>The notices a person chooses together whether a Notice channel sends: those of an Inbox queue, with the mentions in Activity apart from the rest of it; an Appreciation is never sent.</summary>
public enum NoticeTopic
{
    AssignedToMe,
    TeamIntake,
    ReviewsForMe,
    WaitingOnOthers,

    /// <summary>Mentions of the person, or of a team they lead or dispatch for.</summary>
    Mentions,

    /// <summary>Activity without its mentions; the Appreciations in it stay in the Inbox.</summary>
    RestOfActivity,
}
