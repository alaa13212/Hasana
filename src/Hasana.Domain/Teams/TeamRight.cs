namespace Hasana.Domain.Teams;

/// <summary>Something a person may do to a team.</summary>
[Flags]
public enum TeamRight
{
    None = 0,

    /// <summary>Act as the team's lead.</summary>
    Lead = 1,

    /// <summary>Triage the team's Intake and assign its members, as a Dispatcher.</summary>
    Dispatch = 2,

    /// <summary>Add people to the team, remove them and set their role.</summary>
    ManageMembers = 4,

    /// <summary>Create a sub-team below the team.</summary>
    CreateSubTeam = 8,

    /// <summary>Place the team under another parent, or at the top of the tree.</summary>
    Move = 16,

    /// <summary>Create and edit the team's projects and the tasks in them.</summary>
    WorkOnProjects = 32,

    /// <summary>Open the team's Workload and its Report.</summary>
    SeeWorkload = 64,
}
