using Hasana.Application.Projects;

namespace Hasana.Application.Goals;

/// <summary>Where goals live.</summary>
public static class GoalLink
{
    /// <summary>The path of the Goals page on the list last used in the browser, which a goal's page extends with its id.</summary>
    public const string ROOT = "/goals";

    /// <summary>The path of the Organisation's goals.</summary>
    public const string ORGANISATION = $"{ROOT}/organisation";

    /// <summary>The path of the goals the reader owns.</summary>
    public const string MINE = $"{ROOT}/mine";

    /// <summary>The path of the goals of teams, which a team's list extends with its id.</summary>
    public const string TEAMS = $"{ROOT}/teams";

    /// <summary>The path of a goal's page.</summary>
    public static string PathOf(long goalId) => $"{ROOT}/{goalId}";

    /// <summary>The path of the page that composes a new Status update of a goal.</summary>
    public static string NewStatusUpdatePathOf(long goalId) => $"{PathOf(goalId)}/{ProjectLink.STATUS_UPDATES_SEGMENT}/{ProjectLink.NEW_SEGMENT}";

    /// <summary>The path of the page that edits a Status update of a goal.</summary>
    public static string StatusUpdateEditPathOf(long goalId, long statusUpdateId) => $"{PathOf(goalId)}/{ProjectLink.STATUS_UPDATES_SEGMENT}/{statusUpdateId}/{ProjectLink.EDIT_SEGMENT}";

    /// <summary>The path of a team's goals.</summary>
    public static string TeamPathOf(long teamId) => $"{TEAMS}/{teamId}";
}
