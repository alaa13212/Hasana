namespace Hasana.Domain.Inbox;

/// <summary>A queue of the Inbox that notices land in.</summary>
public enum InboxQueue
{
    /// <summary>Tasks assigned to the person, and those of them that are due or late.</summary>
    AssignedToMe,

    /// <summary>Tasks to hand out in a team the person leads or dispatches: those landing in its Intake, or in that of a team below with neither a lead nor a Dispatcher when theirs is the nearest led, unrouted team reviews and Decision requests and the dates of those, those past their triage target, those a departure left behind, and Access requests for the team's projects, portfolios and goals; for a workspace admin, also those for Organisation goals.</summary>
    TeamIntake,

    /// <summary>Work reviews, Decision requests and Wizard rounds waiting on the person.</summary>
    ReviewsForMe,

    /// <summary>
    ///     Triage, first assignment, completion, rejected work, Due date changes and decisions on tasks the person requested, and verdicts, decisions, answers
    ///     and completed finish to start blocking tasks on tasks assigned to them, and answers to Wizard rounds they asked for or added.
    /// </summary>
    WaitingOnOthers,

    /// <summary>Everything else that happened around the person, such as mentions, comments, tasks given to somebody else, new agent connections and infected uploads of theirs.</summary>
    Activity,
}
