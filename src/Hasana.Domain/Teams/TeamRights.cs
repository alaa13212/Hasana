namespace Hasana.Domain.Teams;

/// <summary>What a person may do to one team: their own role in it, if any, and their rights there, including those that flow down from teams above.</summary>
/// <param name="Role">The person's role in the team itself; null when they do not belong to it.</param>
/// <param name="Rights">Everything the person may do to the team.</param>
public sealed record TeamRights(TeamRole? Role, TeamRight Rights)
{
    /// <summary>The rights of someone with no role in the team, above it or in the workspace.</summary>
    public static readonly TeamRights NONE = new(null, TeamRight.None);

    /// <summary>Whether the person may do every one of <paramref name="rights" />.</summary>
    public bool Has(TeamRight rights) => (Rights & rights) == rights;
}
