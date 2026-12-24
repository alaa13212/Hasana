namespace Hasana.Application.Goals;

/// <summary>Where goals live.</summary>
public static class GoalLink
{
    /// <summary>The path of the Organisation's goals, which a goal's page extends with its id.</summary>
    public const string ROOT = "/goals";

    /// <summary>The path of the goals the reader owns.</summary>
    public const string MINE = $"{ROOT}/mine";

    /// <summary>The path of the goals of teams, which a team's list extends with its id.</summary>
    public const string TEAMS = $"{ROOT}/teams";

    /// <summary>The path of a goal's page.</summary>
    public static string PathOf(long goalId) => $"{ROOT}/{goalId}";

    /// <summary>The path of a team's goals.</summary>
    public static string TeamPathOf(long teamId) => $"{TEAMS}/{teamId}";
}
