namespace Hasana.Application.Teams;

/// <summary>Where a team's page lives.</summary>
public static class TeamLink
{
    /// <summary>The path of the teams list, which a team's page extends with its id.</summary>
    public const string ROOT = "/teams";

    /// <summary>The path of a team's page.</summary>
    public static string PathOf(long teamId) => $"{ROOT}/{teamId}";
}
