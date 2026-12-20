using Hasana.Application.AccessRequests;
using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxService(HasanaDbContext db, IVisibility visibility, INoticeWriter writer, IAccessRequestSettling accessRequests, IJobQueue jobs, TimeProvider clock)
    : IInboxService
{
    public async Task<IReadOnlyList<InboxQueueSummary>> GetQueuesAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await accessRequests.SettleAsync(scope.PersonId, cancellationToken);
        IQueryable<InboxItem> listed = ListedIn(Own(scope));
        Dictionary<InboxQueue, int> counts = await listed.Where(item => item.SeenAt == null).GroupBy(item => item.Queue)
            .Select(group => new { Queue = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Queue, group => group.Count, cancellationToken);
        return Enum.GetValues<InboxQueue>().Select(queue => new InboxQueueSummary(queue, counts.GetValueOrDefault(queue))).ToList();
    }

    public async Task<IReadOnlyList<InboxItemView>> GetItemsAsync(InboxQueue queue, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (queue == InboxQueue.TeamIntake)
            await accessRequests.SettleAsync(scope.PersonId, cancellationToken);

        return await ReadAsync(scope, ListedIn(Own(scope)).Where(item => item.Queue == queue).OrderByDescending(item => item.CreatedAt).ThenByDescending(item => item.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetSnoozedAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await ReadAsync(scope, Own(scope).Where(item => item.ArchivedAt == null && item.SnoozedUntil > now).OrderBy(item => item.SnoozedUntil).ThenBy(item => item.Id), cancellationToken);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetArchivedAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await ReadAsync(scope, Own(scope).Where(item => item.ArchivedAt != null).OrderByDescending(item => item.ArchivedAt).ThenByDescending(item => item.Id), cancellationToken);
    }

    public async Task MarkQueueSeenAsync(InboxQueue queue, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<InboxItem> unseen = await ListedIn(await OwnAsync(cancellationToken)).Where(item => item.Queue == queue && item.SeenAt == null).ToListAsync(cancellationToken);
        foreach (InboxItem item in unseen)
            item.MarkSeen(now);

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkSeenAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem item = await FindAsync(itemId, cancellationToken);
        item.MarkSeen(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task SnoozeAsync(SnoozeInboxItemForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        InboxItem item = await FindAsync(form.ItemId, cancellationToken);
        item.Snooze(clock.GetUtcNow(), form.Period);
        await jobs.EnqueueAtAsync(new SnoozeEnd(item.Id), item.SnoozedUntil!.Value, cancellationToken);
    }

    public async Task ArchiveAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem item = await FindAsync(itemId, cancellationToken);
        item.Archive(clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RestoreAsync(long itemId, CancellationToken cancellationToken)
    {
        InboxItem item = await FindAsync(itemId, cancellationToken);
        item.Restore();
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The items of <paramref name="items" />, in its order, worded for the caller.</summary>
    private async Task<IReadOnlyList<InboxItemView>> ReadAsync(ReadScope scope, IQueryable<InboxItem> items, CancellationToken cancellationToken)
    {
        List<InboxItem> read = await items.Include(item => item.Actor).Include(item => item.Task).Include(item => item.Team).Include(item => item.AsanaProject).Include(item => item.Project).Include(item => item.Portfolio)
            .Include(item => item.AccessRequest!.Project!.Team).Include(item => item.AccessRequest!.Portfolio!.Team).Include(item => item.AccessRequest!.AnsweredBy)
            .Include(item => item.AgentConnection!.AgentClient).AsNoTracking().ToListAsync(cancellationToken);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(scope, read.Select(item => item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken))
            .ToDictionary(task => task.Id, task => task.PageProjectId);
        Language language = await db.People.Where(person => person.Id == scope.PersonId).Select(person => person.Language).SingleAsync(cancellationToken);
        HashSet<AccessItem> readable = await ReadableAskedForAsync(scope, read, cancellationToken);
        return read.Select(item => ViewOf(new Placed(item, item.TaskId is { } taskId ? pages.GetValueOrDefault(taskId) : null, readable), language)).ToList();
    }

    private InboxItemView ViewOf(Placed placed, Language language)
    {
        InboxItem item = placed.Item;
        AccessRequest? request = item.AccessRequest;
        string text = writer.Write(request is null
            ? new NoticeWording(item.Kind, item.Actor.NameAs(item.IsByAgent), item.Task?.Name, item.Team?.Name, item.IsInDescription,
                item.AgentConnection?.AgentClient.Name, item.FileName, item.RefusedItems, item.MappingRows, item.AsanaProject?.Name ?? item.Project?.Name ?? item.Portfolio?.Name)
            : AccessWordingOf(item, placed.ReadableAskedFor.Contains(request.Item)), language);
        return InboxItemView.From(item, new InboxItemReadout(text, placed.ProjectId, request is null ? null : AccessRequestView.From(request)));
    }

    /// <summary>The wording of an item about an Access request, naming the item asked for only when <paramref name="isReadable" />.</summary>
    private static NoticeWording AccessWordingOf(InboxItem item, bool isReadable)
    {
        AccessRequest request = item.AccessRequest!;
        (string name, string team) = request.Project is { } project ? (project.Name, project.Team.Name) : (request.Portfolio!.Name, request.Portfolio.Team.Name);
        return new NoticeWording(item.Kind, item.Actor.NameAs(item.IsByAgent), Task: null, team, IsInDescription: false, Project: isReadable ? name : null, AccessKind: request.Item.Kind);
    }

    /// <summary>The items asked for by the Access requests among <paramref name="items" /> that the reader with <paramref name="scope" /> may read.</summary>
    private async Task<HashSet<AccessItem>> ReadableAskedForAsync(ReadScope scope, List<InboxItem> items, CancellationToken cancellationToken)
    {
        long[] projectIds = items.Select(item => item.AccessRequest?.ProjectId).OfType<long>().Distinct().ToArray();
        long[] portfolioIds = items.Select(item => item.AccessRequest?.PortfolioId).OfType<long>().Distinct().ToArray();
        if (projectIds.Length == 0 && portfolioIds.Length == 0)
            return [];

        List<long> projects = await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken);
        List<long> portfolios = await db.Portfolios.Where(scope.Portfolios).Where(portfolio => portfolioIds.Contains(portfolio.Id)).Select(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        return [.. projects.Select(id => new AccessItem(AccessItemKind.Project, id)), .. portfolios.Select(id => new AccessItem(AccessItemKind.Portfolio, id))];
    }

    /// <summary>The caller's items about no task or tasks and projects they may read, comments that stand and Access requests for items not deleted, archived and snoozed ones too.</summary>
    private async Task<IQueryable<InboxItem>> OwnAsync(CancellationToken cancellationToken) => Own(await visibility.GetScopeAsync(cancellationToken));

    private IQueryable<InboxItem> Own(ReadScope scope) =>
        db.InboxItems.Where(item => item.RecipientId == scope.PersonId
                                    && (item.Comment == null || item.Comment.DeletedAt == null)
                                    && (item.TaskId == null || db.Tasks.Where(scope.Tasks).Any(task => task.Id == item.TaskId))
                                    && (item.ProjectId == null || db.Projects.Where(scope.Projects).Any(project => project.Id == item.ProjectId))
                                    && (item.PortfolioId == null || db.Portfolios.Where(scope.Portfolios).Any(portfolio => portfolio.Id == item.PortfolioId))
                                    && (item.AccessRequestId == null || db.AccessRequests.Any(request => request.Id == item.AccessRequestId)));

    private IQueryable<InboxItem> ListedIn(IQueryable<InboxItem> own)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return own.Where(item => item.ArchivedAt == null && (item.SnoozedUntil == null || item.SnoozedUntil <= now));
    }

    private async Task<InboxItem> FindAsync(long itemId, CancellationToken cancellationToken) =>
        await (await OwnAsync(cancellationToken)).SingleOrDefaultAsync(item => item.Id == itemId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownInboxItem);

    private sealed record Placed(InboxItem Item, long? ProjectId, IReadOnlySet<AccessItem> ReadableAskedFor);
}
