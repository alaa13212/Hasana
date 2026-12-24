using Hasana.Domain.People;
using Hasana.Domain.Teams;

namespace Hasana.Infrastructure.People;

/// <summary>The Actor: who a change is made, recorded and told as, and whose rights bind it. It is the session's person or their agent, an Actor that is no person, or for what a job sends the person who made the change.</summary>
internal interface IChangeActor
{
    /// <summary>What sort of Actor it is; <see cref="ActorKind.Hasana" /> for a job nobody is behind.</summary>
    ActorKind Kind { get; }

    /// <summary>Who to record as the maker of a change that may happen with nobody behind it.</summary>
    Maker Maker { get; }

    /// <summary>The id of the person, or of the person the agent acts for; null for an Actor that is no person.</summary>
    long? PersonId { get; }

    bool IsAgent { get; }

    /// <summary>The Rule the Actor is; null for any other.</summary>
    RuleMark? Rule { get; }

    /// <summary>The id of the person, or of the person the agent acts for; refuses an Actor that is no person.</summary>
    long RequirePersonId();

    /// <summary>Who to record as the maker of a change; refuses a request with no session that names no Actor.</summary>
    Maker RequireMaker();

    /// <summary>The Actor's standing in the workspace.</summary>
    Task<WorkspaceStanding> ReadStandingAsync(CancellationToken cancellationToken);

    /// <summary>What the Actor may do to the team with <paramref name="teamId" />, including the rights that flow down from teams above.</summary>
    Task<TeamRights> RightsInAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>What the Actor may do to each of <paramref name="teamIds" />, by team id, as <see cref="RightsInAsync" /> says.</summary>
    Task<IReadOnlyDictionary<long, TeamRights>> RightsInEachAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken);

    /// <summary>Makes what follows with the rights of <paramref name="system" />, recorded and told as made by it.</summary>
    void ActAs(SystemActor system);

    /// <summary>Records and tells what follows as made by <paramref name="personId" />, for a job, which has no session.</summary>
    void RecordAs(long personId);
}
