using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Activity;

internal sealed class TaskActivityService(HasanaDbContext db, ITaskAccess tasks, IVisibility visibility) : ITaskActivityService
{
    private static readonly ActivityKind[] PROJECT_KINDS = [ActivityKind.HomeAdded, ActivityKind.HomeRemoved, ActivityKind.HomeMoved];

    public async Task<IReadOnlyList<ActivityView>> GetActivityAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        List<TaskActivity> entries = await db.TaskActivities.AsNoTracking().Include(activity => activity.Actor)
            .Where(activity => activity.TaskId == taskId)
            .OrderByDescending(activity => activity.At).ThenByDescending(activity => activity.Id)
            .ToListAsync(cancellationToken);
        entries = await WithoutUnreadableProjectsAsync(entries, cancellationToken);
        long[] targetIds = entries.Where(entry => entry.Kind == ActivityKind.Assigned).Select(entry => entry.TargetId!.Value).Distinct().ToArray();
        Dictionary<long, Person> targets = await db.People.AsNoTracking().Where(person => targetIds.Contains(person.Id)).ToDictionaryAsync(person => person.Id, cancellationToken);
        return entries.Select(entry => new ActivityView(PersonSummary.From(entry.Actor), entry.At, entry.Kind, entry.From, entry.To,
            entry.Kind == ActivityKind.Assigned ? PersonSummary.From(targets[entry.TargetId!.Value]) : null)).ToList();
    }

    private async Task<List<TaskActivity>> WithoutUnreadableProjectsAsync(List<TaskActivity> entries, CancellationToken cancellationToken)
    {
        long[] projectIds = entries.Where(entry => PROJECT_KINDS.Contains(entry.Kind)).Select(entry => entry.TargetId!.Value).Distinct().ToArray();
        if (projectIds.Length == 0)
            return entries;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        HashSet<long> readable = (await db.Projects.AsNoTracking().Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken)).ToHashSet();
        return entries.Where(entry => !PROJECT_KINDS.Contains(entry.Kind) || readable.Contains(entry.TargetId!.Value)).ToList();
    }
}
