using Hasana.Application.Drafts;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Drafts;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Drafts;

internal sealed class DraftPlaces(HasanaDbContext db, IWorkChanges changes, IVisibility visibility, ICurrentSession session) : IDraftPlaces
{
    public async Task<IReadOnlyDictionary<DraftPlace, DraftItem>> ReadAsync(IReadOnlyCollection<DraftPlace> places, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<DraftPlace, DraftItem> items = new();
        foreach (IGrouping<DraftKind, long> ofKind in places.GroupBy(place => place.Kind, place => place.ItemId))
        {
            if (DraftKindFacts.Find(ofKind.Key) is not { } facts)
                continue;

            foreach ((long itemId, DraftItem item) in await facts.ReadAsync(db, new AskedDraftItems(ofKind.Distinct().ToArray(), scope), cancellationToken))
                items.Add(new DraftPlace(ofKind.Key, itemId), item);
        }

        return items;
    }

    public async Task<DraftItem> RequireReadAsync(DraftPlace place, CancellationToken cancellationToken) =>
        (await ReadAsync([place], cancellationToken)).TryGetValue(place, out DraftItem item) ? item : throw new RefusedException(DraftKindFacts.Find(place.Kind)?.Unknown ?? Refusal.UnknownTask);

    public async Task ChangeAsync(DraftPlace place, Func<Task> decide, CancellationToken cancellationToken)
    {
        DraftHold held = DraftKindFacts.Find(place.Kind) is { } facts ? await facts.FindHeldAsync(db, place.ItemId, cancellationToken) : default;
        if (held.GoalId is { } goalId)
        {
            await db.ChangeHoldingPersonAsync(session.RequirePersonId(), () => db.ChangeHoldingGoalAsync(goalId, async () =>
            {
                await decide();
                await db.SaveChangesAsync(cancellationToken);
            }));
        }
        else if (held.ProjectId is { } projectId)
            await changes.ChangeOnProjectAsync(projectId, decide, cancellationToken);
        else
            await changes.ChangeTasksAsync(held.TaskId is { } taskId ? [taskId] : [], decide, cancellationToken);
    }
}
