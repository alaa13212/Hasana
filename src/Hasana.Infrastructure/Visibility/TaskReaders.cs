using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Visibility;

internal sealed class TaskReaders(HasanaDbContext db, IVisibility visibility) : ITaskReaders
{
    /// <summary>How many people one query asks about.</summary>
    private const int PEOPLE_AT_ONCE = 20;

    /// <summary>What everybody in the workspace may read, whatever their teams.</summary>
    private static readonly ReadScope ANYBODY = new(ReadScope.NOBODY_ID, new ReadReach(false, false, [], []));

    public async Task<IReadOnlySet<long>> FindOutsidersAsync(long[] personIds, long taskId, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> task = db.Tasks.Where(item => item.Id == taskId);
        if (personIds.Length == 0 || await task.AnyAsync(ANYBODY.Tasks, cancellationToken))
            return new HashSet<long>();

        IReadOnlyList<ReadScope> scopes = await visibility.GetScopesOfAsync(personIds, cancellationToken);
        List<long> readers = await scopes.Select(scope => task.Where(scope.Tasks).Select(_ => scope.PersonId)).Aggregate(Queryable.Concat).ToListAsync(cancellationToken);
        return personIds.Except(readers).ToHashSet();
    }

    public async Task<bool> WouldGainReadersAsync(long taskId, Project project, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> task = db.Tasks.Where(item => item.Id == taskId);
        if (await task.AnyAsync(ANYBODY.Tasks, cancellationToken))
            return false;

        if (project.Visibility == ItemVisibility.Public)
            return true;

        long[] teamIds = (await db.ReadTeamTreeAsync(cancellationToken)).SelfAndAbove(project.TeamId);
        List<long> near = await db.People.Where(person => person.DeactivatedAt == null
                                                          && (db.TeamMemberships.Any(seat => seat.PersonId == person.Id && teamIds.Contains(seat.TeamId))
                                                              || db.Projects.Any(item => item.Id == project.Id && item.Members.Any(member => member.PersonId == person.Id))))
            .Select(person => person.Id).ToListAsync(cancellationToken);
        IQueryable<Project> listing = db.Projects.Where(item => item.Id == project.Id);
        foreach (long[] some in near.Chunk(PEOPLE_AT_ONCE))
        {
            IReadOnlyList<ReadScope> scopes = await visibility.GetScopesOfAsync(some, cancellationToken);
            if (await scopes.Select(NewlyReadBy).Aggregate(Queryable.Concat).AnyAsync(cancellationToken))
                return true;
        }

        return false;

        IQueryable<long> NewlyReadBy(ReadScope scope)
        {
            IQueryable<TaskItem> read = task.Where(scope.Tasks);
            return listing.Where(scope.Projects).Where(_ => !read.Any()).Select(item => item.Id);
        }
    }
}
