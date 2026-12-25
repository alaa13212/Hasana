namespace Hasana.Application.Teams;

/// <summary>What deleting or retiring a team would meet: what is in the way of it, and what elsewhere names the team.</summary>
public sealed record TeamRemovalCheck(IReadOnlyList<TeamHindrance> Hindrances, TeamUses Uses)
{
    /// <summary>Whether nothing is in the way.</summary>
    public bool IsClear => Hindrances.Count == 0;

    /// <summary>What <paramref name="hindrances" /> and <paramref name="uses" /> say.</summary>
    public static TeamRemovalCheck From(IReadOnlyList<TeamHindrance> hindrances, TeamUses uses) => new(hindrances, uses);
}
