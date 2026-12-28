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

    /// <summary>The portfolios Asana lists to the token: those its owner owns, or all of them for a service account.</summary>
    Portfolios,

    /// <summary>A portfolio that another one holds, or that is shared with the token's owner or starred by them.</summary>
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

    /// <summary>The portfolios the token's owner is a member of.</summary>
    SharedPortfolios,

    /// <summary>The portfolios the token's owner starred.</summary>
    StarredPortfolios,

    /// <summary>The task templates Asana lists in a project.</summary>
    TaskTemplates,

    /// <summary>A task template, with its subtasks.</summary>
    TaskTemplate,

    /// <summary>The record of a link attached to a task template, whose address the template does not give.</summary>
    TaskTemplateLink,

    /// <summary>The project templates of an Asana team.</summary>
    ProjectTemplates,

    /// <summary>The photo of a user.</summary>
    Photo = 40,
}
