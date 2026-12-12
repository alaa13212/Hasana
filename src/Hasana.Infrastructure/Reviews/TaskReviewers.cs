using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviewers(HasanaDbContext db, ITeamRights rights) : ITaskReviewers
{
    public async Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken)
    {
        long[] teamIds = [task.Project.TeamId, task.AssigningTeamId];
        List<TeamMembership> guests = await db.TeamMemberships.AsNoTracking()
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role == TeamRole.Guest)
            .ToListAsync(cancellationToken);
        List<long> barred = new();
        foreach (TeamMembership seat in guests)
        {
            if (!VerdictRule.MayReview(await rights.GetAsync(seat.PersonId, seat.TeamId, cancellationToken)))
                barred.Add(seat.PersonId);
        }

        List<Person> people = await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null && !barred.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }
}
