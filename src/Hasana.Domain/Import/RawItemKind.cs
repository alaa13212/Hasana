namespace Hasana.Domain.Import;

/// <summary>What a stored item of the Raw crawl holds, in the order a crawl fetches them.</summary>
public enum RawItemKind
{
    Projects,

    Teams,

    Users,

    WorkspaceMemberships,

    CustomFields,

    Tags,

    Project,

    Sections,

    Tasks,

    Subtasks,

    Stories,

    Attachments,

    /// <summary>The content of an attached file.</summary>
    File,

    /// <summary>The portfolios Asana lists to the token.</summary>
    Portfolios,

    /// <summary>A portfolio another one holds.</summary>
    Portfolio,

    /// <summary>The projects and portfolios a portfolio holds.</summary>
    PortfolioItems,

    /// <summary>A portfolio's members, each with their access level.</summary>
    PortfolioMembers,

    /// <summary>A project's status updates.</summary>
    StatusUpdates,

    /// <summary>The tasks a task waits on, each with the type of its dependency.</summary>
    Dependencies,

    /// <summary>The tasks that wait on a task, each with the type of its dependency.</summary>
    Dependents,

    /// <summary>The goals Asana lists to the token, open and closed.</summary>
    Goals,

    /// <summary>What contributes to a goal: goals, projects, portfolios and tasks.</summary>
    GoalConnections,

    /// <summary>A goal's members, each with their access level.</summary>
    GoalMembers,

    /// <summary>A goal's Status updates.</summary>
    GoalStatusUpdates,

    /// <summary>The photo of a user.</summary>
    Photo = 40,
}
