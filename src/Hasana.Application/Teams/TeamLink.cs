namespace Hasana.Application.Teams;

/// <summary>Where a team's page lives.</summary>
public static class TeamLink
{
    /// <summary>The path of a team's page.</summary>
    public static string PathOf(long teamId) => $"/teams/{teamId}";
}
