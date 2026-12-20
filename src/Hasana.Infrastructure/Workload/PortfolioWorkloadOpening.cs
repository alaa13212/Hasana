using Hasana.Application.Tasks;
using Hasana.Application.Workload;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Workload;

/// <summary>
///     A portfolio's Workload: a group for each team its held tasks are assigned in, by name, each with whoever holds one there, guests included; no
///     Intake.
/// </summary>
internal sealed class PortfolioWorkloadOpening(HasanaDbContext db, WorkloadScope scope, string name, IQueryable<long> viewedProjectIds)
    : WorkloadOpeningBase(db, scope, name, viewedProjectIds)
{
    public override IReadOnlyCollection<long> IntakeTeamIds => [];

    public override IReadOnlyDictionary<long, TriageRights> Triage => new Dictionary<long, TriageRights>();

    public override async Task<IReadOnlyList<SeatedPeople>> ReadSeatedAsync(CancellationToken cancellationToken)
    {
        var seats = await HeldTasks()
            .Select(task => new { TeamId = task.AssigneeTeamId!.Value, TeamName = task.AssigneeTeam!.Name, PersonId = task.AssigneeId!.Value })
            .Distinct()
            .ToListAsync(cancellationToken);
        long[] personIds = seats.Select(seat => seat.PersonId).Distinct().ToArray();
        Dictionary<long, Person> people = await Db.People.AsNoTracking().Where(person => personIds.Contains(person.Id)).ToDictionaryAsync(person => person.Id, cancellationToken);
        return seats.GroupBy(seat => (seat.TeamId, seat.TeamName))
            .OrderBy(team => team.Key.TeamName, StringComparer.CurrentCultureIgnoreCase).ThenBy(team => team.Key.TeamId)
            .Select(team => new SeatedPeople(team.Key.TeamId, team.Key.TeamName, team.Select(seat => people[seat.PersonId]).ToList()))
            .ToList();
    }

    public override Task<long[]> ReadGroupTeamIdsAsync(CancellationToken cancellationToken) =>
        HeldTasks().Select(task => task.AssigneeTeamId!.Value).Distinct().ToArrayAsync(cancellationToken);
}
