using Hasana.Application.Goals;
using Hasana.Application.Visibility;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalActivityReader(HasanaDbContext db, IVisibility visibility) : IGoalActivityReader
{
    public async Task<IReadOnlyList<GoalActivityView>> ReadAsync(long goalId, int? count, CancellationToken cancellationToken)
    {
        IQueryable<GoalActivity> newestFirst = db.GoalActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.FromOwner).Include(entry => entry.ToOwner)
            .Where(entry => entry.GoalId == goalId)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id);
        List<GoalActivity> entries = await (count is { } take ? newestFirst.Take(take) : newestFirst).ToListAsync(cancellationToken);
        long[] ids = entries.Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = await db.GoalDescriptionRevisions.Where(revision => ids.Contains(revision.ActivityId))
            .ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        Dictionary<long, string> itemNames = await ReadItemNamesAsync(ids, cancellationToken);
        return entries.Select(entry => GoalActivityView.From(entry,
            new GoalActivityReadout(revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null, itemNames.GetValueOrDefault(entry.Id)))).ToList();
    }

    /// <summary>The names of the connected items the caller may read, each by the id of the entry about it, among the entries with <paramref name="entryIds" />.</summary>
    private async Task<Dictionary<long, string>> ReadItemNamesAsync(long[] entryIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<GoalActivity> about = db.GoalActivities.Where(entry => entryIds.Contains(entry.Id) && entry.ItemKind != null);
        return await about.Join(db.Goals.Where(scope.Goals), entry => entry.SubgoalId, goal => goal.Id, (entry, goal) => new { entry.Id, goal.Name })
            .Concat(about.Join(db.Projects.Where(scope.Projects), entry => entry.ProjectId, project => project.Id, (entry, project) => new { entry.Id, project.Name }))
            .Concat(about.Join(db.Portfolios.Where(scope.Portfolios), entry => entry.PortfolioId, portfolio => portfolio.Id, (entry, portfolio) => new { entry.Id, portfolio.Name }))
            .ToDictionaryAsync(named => named.Id, named => named.Name, cancellationToken);
    }
}
