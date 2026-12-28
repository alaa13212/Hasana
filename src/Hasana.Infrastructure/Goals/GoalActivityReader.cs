using Hasana.Application.Activity;
using Hasana.Application.Goals;
using Hasana.Application.Visibility;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalActivityReader(HasanaDbContext db, IVisibility visibility) : IGoalActivityReader
{
    public async Task<ActivityPage<GoalActivityView>> ReadAsync(ActivityQuery query, int size, CancellationToken cancellationToken)
    {
        ActivityPage<GoalActivity> page = await db.GoalActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.FromOwner).Include(entry => entry.ToOwner)
            .Where(entry => entry.GoalId == query.ItemId)
            .ReadPageAsync(query.Before, size, cancellationToken);
        long[] ids = page.Items.Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = await db.GoalDescriptionRevisions.Where(revision => ids.Contains(revision.ActivityId))
            .ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        Dictionary<long, string> itemNames = await ReadItemNamesAsync(ids, cancellationToken);
        return page.As(entry => GoalActivityView.From(entry,
            new GoalActivityReadout(revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null, itemNames.GetValueOrDefault(entry.Id))));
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
