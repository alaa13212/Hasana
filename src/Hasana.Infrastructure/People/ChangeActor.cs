using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.People;

internal sealed class ChangeActor(HasanaDbContext db, ICurrentSession session) : IChangeActor
{
    private long? _recordedId;
    private SystemActor? _system;

    public ActorKind Kind
    {
        get
        {
            if (_system is not null)
                return _system.Kind;

            if (PersonId is null)
                return ActorKind.Hasana;

            return IsAgent ? ActorKind.Agent : ActorKind.Person;
        }
    }

    public long? PersonId => _system is null ? _recordedId ?? session.PersonId : null;

    public bool IsAgent => _system is null && _recordedId is null && session.IsAgent;

    public long RequirePersonId()
    {
        if (_system is not null)
            throw new InvalidOperationException($"The change needs a person, and {_system.Kind} is none.");

        return _recordedId ?? session.RequirePersonId();
    }

    public Maker RequireMaker() => new(Kind, _system is null ? RequirePersonId() : null);

    public async Task<WorkspaceStanding> ReadStandingAsync(CancellationToken cancellationToken) =>
        _system?.Standing ?? await db.ReadStandingAsync(RequirePersonId(), cancellationToken);

    public async Task<TeamRights> RightsInAsync(long teamId, CancellationToken cancellationToken) =>
        (await RightsInEachAsync([teamId], cancellationToken))[teamId];

    public async Task<IReadOnlyDictionary<long, TeamRights>> RightsInEachAsync(IEnumerable<long> teamIds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await ReadStandingAsync(cancellationToken);
        return teamIds.Distinct().ToDictionary(teamId => teamId, teamId => tree.RightsIn(teamId, standing));
    }

    public void ActAs(SystemActor system) => (_system, _recordedId) = (system, null);

    public void RecordAs(long personId) => (_system, _recordedId) = (null, personId);
}
