namespace Hasana.Server.Client.Components;

/// <summary>What the items of a portfolio's page can be in order of.</summary>
public enum PortfolioSort
{
    /// <summary>In the portfolio's own order.</summary>
    Position,

    /// <summary>By name.</summary>
    Name,

    /// <summary>In the order of the statuses a project can have, projects without one last.</summary>
    Status,

    /// <summary>The smallest part of the tasks completed first, projects without progress last.</summary>
    Progress,

    /// <summary>Earliest Target finish first, items without one last.</summary>
    TargetFinish,

    /// <summary>By the name of the owning team.</summary>
    OwningTeam,

    /// <summary>By the name of the Project owner, projects without one last.</summary>
    ProjectOwner,

    /// <summary>Most late tasks first.</summary>
    LateTasks,
}
