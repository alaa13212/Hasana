namespace Hasana.Domain.Teams;

/// <summary>A person's role in one team they belong to, strongest first.</summary>
public enum TeamRole
{
    /// <summary>Runs the team, and acts as lead and Dispatcher of every team below it.</summary>
    Lead,

    /// <summary>Triages the team's Intake and assigns its members on the lead's behalf, in this team and every team below.</summary>
    Dispatcher,

    /// <summary>Works in the team.</summary>
    Member,

    /// <summary>Sees and comments on the team's tasks shared with them and may request work, but never assigns, reviews or is assigned.</summary>
    Guest,
}
