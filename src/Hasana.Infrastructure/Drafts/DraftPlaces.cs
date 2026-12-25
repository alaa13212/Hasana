using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Drafts;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftPlaces(HasanaDbContext db, IWorkChanges changes, IVisibility visibility) : IDraftPlaces
{
    public async Task<IReadOnlyDictionary<DraftPlace, DraftItem>> ReadAsync(IReadOnlyCollection<DraftPlace> places, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<DraftPlace, DraftItem> items = new();
        foreach (IGrouping<DraftKind, long> ofKind in places.GroupBy(place => place.Kind, place => place.ItemId))
        {
            foreach ((long itemId, DraftItem item) in await ReadAsync(ofKind.Key, new Asked(ofKind.Distinct().ToArray(), scope), cancellationToken))
                items.Add(new DraftPlace(ofKind.Key, itemId), item);
        }

        return items;
    }

    public async Task<DraftItem> RequireReadAsync(DraftPlace place, CancellationToken cancellationToken) =>
        (await ReadAsync([place], cancellationToken)).TryGetValue(place, out DraftItem item) ? item : throw new RefusedException(RefusalOf(place.Kind));

    public async Task ChangeAsync(DraftPlace place, Func<Task> decide, CancellationToken cancellationToken)
    {
        if (place.Kind == DraftKind.GoalStatusUpdate)
        {
            await db.ChangeHoldingGoalAsync(place.ItemId, async () =>
            {
                await decide();
                await db.SaveChangesAsync(cancellationToken);
            });
            return;
        }

        if (await FindProjectIdAsync(place, cancellationToken) is { } projectId)
            await changes.ChangeOnProjectAsync(projectId, decide, cancellationToken);
        else
            await changes.ChangeTasksAsync(await FindTaskIdsAsync(place, cancellationToken), decide, cancellationToken);
    }

    private static Refusal RefusalOf(DraftKind kind) => kind switch
    {
        DraftKind.StatusUpdate => Refusal.UnknownProject,
        DraftKind.GoalStatusUpdate => Refusal.UnknownGoal,
        DraftKind.StatusUpdateComment => Refusal.UnknownStatusUpdate,
        DraftKind.Verdict => Refusal.UnknownDeliverable,
        _ => Refusal.UnknownTask,
    };

    private async Task<IReadOnlyDictionary<long, DraftItem>> ReadAsync(DraftKind kind, Asked asked, CancellationToken cancellationToken)
    {
        (long[] ids, ReadScope scope) = asked;
        return kind switch
        {
            DraftKind.Comment => await db.Tasks.Where(scope.Tasks).Where(task => ids.Contains(task.Id))
                .ToDictionaryAsync(task => task.Id, task => new DraftItem(task.Name, string.Empty, task.Id, null, task.IsClosed), cancellationToken),
            DraftKind.StatusUpdate => await db.Projects.Where(scope.Projects).Where(project => ids.Contains(project.Id)).Select(project => new { project.Id, project.Name })
                .ToDictionaryAsync(project => project.Id, project => new DraftItem(project.Name, string.Empty, null, project.Id, false), cancellationToken),
            DraftKind.GoalStatusUpdate => await db.Goals.Where(scope.Goals).Where(goal => ids.Contains(goal.Id)).Select(goal => new { goal.Id, goal.Name })
                .ToDictionaryAsync(goal => goal.Id, goal => new DraftItem(goal.Name, string.Empty, null, null, false), cancellationToken),
            DraftKind.StatusUpdateComment => await db.StatusUpdates.ReadableIn(scope).Where(update => ids.Contains(update.Id)).Select(update => new { update.Id, update.Title, update.ProjectId, ProjectName = update.Project.Name })
                .ToDictionaryAsync(update => update.Id, update => new DraftItem(update.ProjectName, update.Title, null, update.ProjectId, false), cancellationToken),
            DraftKind.Verdict => await db.Deliverables.WherePart(deliverable => deliverable.Review.Task, scope.Tasks).Where(deliverable => ids.Contains(deliverable.Id))
                .Select(deliverable => new { deliverable.Id, deliverable.Name, deliverable.Review.TaskId, TaskName = deliverable.Review.Task.Name })
                .ToDictionaryAsync(deliverable => deliverable.Id, deliverable => new DraftItem(deliverable.TaskName, deliverable.Name, deliverable.TaskId, null, false), cancellationToken),
            _ => new Dictionary<long, DraftItem>(),
        };
    }

    /// <summary>The id of the project whose row posting in <paramref name="place" /> holds; null for a place on a task.</summary>
    private async Task<long?> FindProjectIdAsync(DraftPlace place, CancellationToken cancellationToken) => place.Kind switch
    {
        DraftKind.StatusUpdate => place.ItemId,
        DraftKind.StatusUpdateComment => await db.StatusUpdates.Where(update => update.Id == place.ItemId).Select(update => (long?)update.ProjectId).SingleOrDefaultAsync(cancellationToken),
        _ => null,
    };

    private async Task<long[]> FindTaskIdsAsync(DraftPlace place, CancellationToken cancellationToken) => place.Kind switch
    {
        DraftKind.Comment => [place.ItemId],
        DraftKind.Verdict => await db.Deliverables.Where(deliverable => deliverable.Id == place.ItemId).Select(deliverable => deliverable.Review.TaskId).ToArrayAsync(cancellationToken),
        _ => [],
    };

    /// <summary>The ids of the items to read and what the caller may read.</summary>
    private readonly record struct Asked(long[] ItemIds, ReadScope Scope);
}
