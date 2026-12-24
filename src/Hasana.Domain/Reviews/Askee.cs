namespace Hasana.Domain.Reviews;

/// <summary>Who a round is asked of: a person, else a team that has not routed it, else GitHub.</summary>
public readonly record struct Askee(long? PersonId, long? TeamId)
{
    /// <summary>GitHub, for a pull request.</summary>
    public static readonly Askee GIT_HUB = new(null, null);

    /// <summary>The person with <paramref name="personId" />.</summary>
    public static Askee OfPerson(long personId) => new(personId, null);

    /// <summary>The unrouted team with <paramref name="teamId" />.</summary>
    public static Askee OfTeam(long teamId) => new(null, teamId);
}
