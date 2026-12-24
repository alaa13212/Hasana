using Hasana.Application.AccessRequests;
using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxService(HasanaDbContext db, IVisibility visibility, IPageLanguage pageLanguage, INoticeWriter writer, IInboxStandingReader standings, IJobQueue jobs, TimeProvider clock) : IInboxService
{
    public async Task<IReadOnlyList<InboxQueueSummary>> GetQueuesAsync(CancellationToken cancellationToken)
    {
        IQueryable<InboxItem> listed = ListedIn(await OwnAsync(cancellationToken));
        Dictionary<InboxQueue, int> counts = await listed.Where(item => item.SeenAt == null).GroupBy(item => item.Queue)
            .Select(group => new { Queue = group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Queue, group => group.Count, cancellationToken);
        return InboxQueueSummary.ListOf(counts);
    }

    public async Task<IReadOnlyList<InboxItemView>> GetItemsAsync(InboxQueue queue, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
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

    /// <summary>The items of <paramref name="items" />, in its order, worded in the caller's page language, else their saved one.</summary>
    private async Task<IReadOnlyList<InboxItemView>> ReadAsync(ReadScope scope, IQueryable<InboxItem> items, CancellationToken cancellationToken)
    {
        List<InboxItem> read = await items.Include(item => item.Actor).Include(item => item.Task).Include(item => item.Team).Include(item => item.AsanaProject).Include(item => item.Project).Include(item => item.Portfolio).Include(item => item.Goal)
            .Include(item => item.AccessRequest!.Project!.Team).Include(item => item.AccessRequest!.Portfolio!.Team).Include(item => item.AccessRequest!.AnsweredBy)
            .Include(item => item.AgentConnection!.AgentClient).AsNoTracking().ToListAsync(cancellationToken);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(scope, read.Select(item => item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken))
            .ToDictionary(task => task.Id, task => task.PageProjectId);
        Language language = pageLanguage.Current ?? await db.People.Where(person => person.Id == scope.PersonId).Select(person => person.Language).SingleAsync(cancellationToken);
        IReadOnlySet<AccessItem> readable = await visibility.ReadableAmongAsync(scope, read.Select(item => item.AccessRequest?.Item).OfType<AccessItem>().ToList(), cancellationToken);
        IReadOnlyDictionary<long, AskedStanding> asked = await standings.ReadAsync(scope.PersonId, read, cancellationToken);
        return read.Select(item => ViewOf(new Placed(item, item.TaskId is { } taskId ? pages.GetValueOrDefault(taskId) : null, readable, asked[item.Id]), language)).ToList();
    }

    private InboxItemView ViewOf(Placed placed, Language language)
    {
        InboxItem item = placed.Item;
        AccessRequest? request = item.AccessRequest;
        NoticeWording wording = request is null
            ? new NoticeWording(item.Kind, item.ActorKind, item.ActorKind.NameOf(item.Actor), item.Task?.Name, item.Team?.Name, item.IsInDescription,
                item.AgentConnection?.AgentClient.Name, item.FileName, item.RefusedItems, item.MappingRows, item.AsanaProject?.Name ?? item.Project?.Name ?? item.Portfolio?.Name ?? item.Goal?.Name)
            : AccessWordingOf(item, placed.ReadableAskedFor.Contains(request.Item));
        return InboxItemView.From(item, new InboxItemReadout(writer.Write(wording, language), placed.ProjectId, request is null ? null : AccessRequestView.From(request), placed.Standing.Asked, placed.Standing.Standing,
            wording.Task ?? wording.Project));
    }

    /// <summary>The wording of an item about an Access request, naming the item asked for only when <paramref name="isReadable" />.</summary>
    private static NoticeWording AccessWordingOf(InboxItem item, bool isReadable)
    {
        AccessRequest request = item.AccessRequest!;
        return new NoticeWording(item.Kind, item.ActorKind, item.ActorKind.NameOf(item.Actor), Task: null, request.ItemTeam.Name, IsInDescription: false, Project: isReadable ? request.ItemName : null,
            AccessKind: request.Item.Kind);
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

    private sealed record Placed(InboxItem Item, long? ProjectId, IReadOnlySet<AccessItem> ReadableAskedFor, AskedStanding Standing);
}
