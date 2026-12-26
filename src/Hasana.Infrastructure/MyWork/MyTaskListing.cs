using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.MyWork;

internal sealed class MyTaskListing(HasanaDbContext db, IOwedAnswers owedAnswers, TimeProvider clock) : IMyTaskListing
{
    public async Task<IQueryable<TaskItem>> QueryAsync(long personId, CancellationToken cancellationToken)
    {
        IQueryable<OwedAnswer> owed = await owedAnswers.QueryAsync(personId, cancellationToken);
        DateTimeOffset since = clock.GetUtcNow() - MyTaskPlace.COMPLETED_SPAN;
        return db.Tasks.Where(task => task.AssigneeId == personId && (task.ClosedAt == null || task.ClosedAt >= since) || task.ClosedAt == null && owed.Any(answer => answer.TaskId == task.Id));
    }
}
