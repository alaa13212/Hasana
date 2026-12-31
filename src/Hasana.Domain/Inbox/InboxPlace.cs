namespace Hasana.Domain.Inbox;

/// <summary>A kind of place an Inbox item about no task opens.</summary>
public enum InboxPlace
{
    /// <summary>None: the item is about a task, or is read and answered in the Inbox.</summary>
    Nothing,

    /// <summary>The Overview of the item's project.</summary>
    ProjectOverview,

    /// <summary>The Decisions tab of the item's project.</summary>
    ProjectDecisions,

    /// <summary>The Forms of the item's project.</summary>
    ProjectForms,

    /// <summary>The page of the item's Rule.</summary>
    Rule,

    /// <summary>The item's portfolio.</summary>
    Portfolio,

    /// <summary>The page of the item's goal.</summary>
    Goal,

    /// <summary>The portfolio, the page of the goal, or the Overview of the project, the recipient was given access to.</summary>
    GrantedItem,

    /// <summary>The page of the item's Task template, or of its project template.</summary>
    Template,

    /// <summary>The Intake of the item's team.</summary>
    Intake,

    /// <summary>The import from Asana.</summary>
    Import,

    /// <summary>The Organisation settings.</summary>
    OrganisationSettings,

    /// <summary>The recipient's Connected agents.</summary>
    ConnectedAgents,

    /// <summary>The organisation's connection to Slack.</summary>
    SlackSettings,

    /// <summary>The item's Daily check among those of the organisation.</summary>
    DailyCheck,

    /// <summary>The recipient's Notice channels.</summary>
    NoticeChannels,
}
