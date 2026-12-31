namespace Hasana.Application.Teams;

/// <summary>What of a team keeps it from being deleted or retired.</summary>
public enum TeamHindranceKind
{
    SubTeams,
    Projects,
    Portfolios,
    Goals,
    ProjectTemplates,

    /// <summary>Tasks assigned to the team, open or closed.</summary>
    Tasks,

    /// <summary>Tasks with a review the team was ever asked for, or an Expected deliverable it is to approve.</summary>
    Reviews,

    /// <summary>Tasks with a decision the team was ever asked for.</summary>
    Decisions,
    DeletedProjects,
    DeletedGoals,
    DeletedProjectTemplates,

    /// <summary>Deleted tasks that are assigned to the team, or whose reviews or decisions it was asked for.</summary>
    DeletedTasks,

    /// <summary>Teams right below it that are not retired.</summary>
    TeamsInUse,

    /// <summary>Projects neither completed nor archived.</summary>
    ActiveProjects,
    OpenGoals,
    OpenTasks,
    OpenReviews,
    OpenDecisions,
}
