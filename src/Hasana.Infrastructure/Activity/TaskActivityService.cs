using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class TaskActivityService(HasanaDbContext db, ITaskAccess tasks) : ITaskActivityService
{
    public async Task<IReadOnlyList<ActivityView>> GetActivityAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        List<TaskActivity> entries = await db.TaskActivities.AsNoTracking().Include(activity => activity.Actor)
            .Where(activity => activity.TaskId == taskId)
            .OrderByDescending(activity => activity.At).ThenByDescending(activity => activity.Id)
            .ToListAsync(cancellationToken);
        long[] targetIds = entries.Where(entry => entry.Kind == ActivityKind.Assigned).Select(entry => entry.TargetId!.Value).Distinct().ToArray();
        Dictionary<long, Person> targets = await db.People.AsNoTracking().Where(person => targetIds.Contains(person.Id)).ToDictionaryAsync(person => person.Id, cancellationToken);
        return entries.Select(entry => new ActivityView(PersonSummary.From(entry.Actor), entry.At, entry.Kind, entry.From, entry.To,
            entry.Kind == ActivityKind.Assigned ? PersonSummary.From(targets[entry.TargetId!.Value]) : null)).ToList();
    }
}
