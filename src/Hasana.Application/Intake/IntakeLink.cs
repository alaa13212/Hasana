namespace Hasana.Application.Intake;

/// <summary>Where a team's Intake lives.</summary>
public static class IntakeLink
{
    /// <summary>The route of a team's Intake.</summary>
    public const string ROUTE = "/teams/{TeamId:long}/intake";

    /// <summary>The path of the Intake of the team with <paramref name="teamId" />.</summary>
    public static string PathOf(long teamId) => $"/teams/{teamId}/intake";
}
