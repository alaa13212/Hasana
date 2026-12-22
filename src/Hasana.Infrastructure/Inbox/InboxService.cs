using Hasana.Application.AccessRequests;
using Hasana.Application.Inbox;
using Hasana.Application.Jobs;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class InboxService(HasanaDbContext db, IVisibility visibility, IPageLanguage pageLanguage, INoticeWriter writer, IJobQueue jobs, TimeProvider clock) : IInboxService
{
    private static readonly InboxItemStanding SETTLED = new(IsSettled: true);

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
        List<InboxItem> read = await items.Include(item => item.Actor).Include(item => item.Task).Include(item => item.Team).Include(item => item.AsanaProject).Include(item => item.Project).Include(item => item.Portfolio)
            .Include(item => item.AccessRequest!.Project!.Team).Include(item => item.AccessRequest!.Portfolio!.Team).Include(item => item.AccessRequest!.AnsweredBy)
            .Include(item => item.AgentConnection!.AgentClient).AsNoTracking().ToListAsync(cancellationToken);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(scope, read.Select(item => item.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken))
            .ToDictionary(task => task.Id, task => task.PageProjectId);
        Language language = pageLanguage.Current ?? await db.People.Where(person => person.Id == scope.PersonId).Select(person => person.Language).SingleAsync(cancellationToken);
        IReadOnlySet<AccessItem> readable = await visibility.ReadableAmongAsync(scope, read.Select(item => item.AccessRequest?.Item).OfType<AccessItem>().ToList(), cancellationToken);
        StandingContext context = await ReadStandingContextAsync(scope.PersonId, read, cancellationToken);
        return read.Select(item => ViewOf(new Placed(item, item.TaskId is { } taskId ? pages.GetValueOrDefault(taskId) : null, readable, context), language)).ToList();
    }

    private InboxItemView ViewOf(Placed placed, Language language)
    {
        InboxItem item = placed.Item;
        AccessRequest? request = item.AccessRequest;
        string text = writer.Write(request is null
            ? new NoticeWording(item.Kind, item.Actor.NameAs(item.IsByAgent), item.Task?.Name, item.Team?.Name, item.IsInDescription,
                item.AgentConnection?.AgentClient.Name, item.FileName, item.RefusedItems, item.MappingRows, item.AsanaProject?.Name ?? item.Project?.Name ?? item.Portfolio?.Name)
            : AccessWordingOf(item, placed.ReadableAskedFor.Contains(request.Item)), language);
        (string? asked, InboxItemStanding standing) = StandingOf(item, placed.Context);
        return InboxItemView.From(item, new InboxItemReadout(text, placed.ProjectId, request is null ? null : AccessRequestView.From(request), asked, standing));
    }

    private async Task<StandingContext> ReadStandingContextAsync(long personId, List<InboxItem> read, CancellationToken cancellationToken)
    {
        long[] reviewItemIds = read.Where(item => IsAboutReview(item.Kind)).Select(item => item.Id).ToArray();
        ILookup<long, LinkedReviewRound> reviewRounds = reviewItemIds.Length == 0
            ? EmptyLookup<LinkedReviewRound>()
            : (await db.InboxItemReviewRounds.AsNoTracking()
                .Where(link => reviewItemIds.Contains(link.InboxItemId))
                .Select(link => new LinkedReviewRound(
                    link.InboxItemId,
                    link.ReviewRoundId,
                    link.ReviewRound.Deliverable.Name,
                    link.ReviewRound.DueDate,
                    !link.ReviewRound.Deliverable.Rounds.Any(other => other.Number > link.ReviewRound.Number),
                    link.ReviewRound.EndedAt != null,
                    link.ReviewRound.Deliverable.IsAwaited,
                    link.ReviewRound.Deliverable.TeamId,
                    link.ReviewRound.AuthorId,
                    link.ReviewRound.Deliverable.Review.Task.ClosedAt != null,
                    link.ReviewRound.Deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId && reviewer.IsAwaited)))
                .ToListAsync(cancellationToken))
                .ToLookup(round => round.InboxItemId);

        long[] decisionItemIds = read.Where(item => IsAboutDecision(item.Kind)).Select(item => item.Id).ToArray();
        ILookup<long, LinkedDecisionRound> decisionRounds = decisionItemIds.Length == 0
            ? EmptyLookup<LinkedDecisionRound>()
            : (await db.InboxItemDecisionRounds.AsNoTracking()
                .Where(link => decisionItemIds.Contains(link.InboxItemId))
                .Select(link => new LinkedDecisionRound(
                    link.InboxItemId,
                    link.DecisionRoundId,
                    link.DecisionRound.Question,
                    link.DecisionRound.AnswerBy,
                    link.DecisionRound.EndedAt != null,
                    link.DecisionRound.Outcome != null,
                    link.DecisionRound.DeciderId,
                    link.DecisionRound.TeamId,
                    link.DecisionRound.AuthorId,
                    link.DecisionRound.Request.Task.ClosedAt != null))
                .ToListAsync(cancellationToken))
                .ToLookup(round => round.InboxItemId);

        long[] assignedTaskIds = read.Where(item => item.Kind == NoticeKind.Assigned && item.TaskId is not null).Select(item => item.TaskId!.Value).Distinct().ToArray();
        HashSet<long> pausedTasks = assignedTaskIds.Length == 0
            ? []
            : (await db.OpenDueDatePauses.AsNoTracking().Where(pause => assignedTaskIds.Contains(pause.TaskId)).Select(pause => pause.TaskId).Distinct().ToListAsync(cancellationToken)).ToHashSet();

        HashSet<long> routedTeams = read.Any(item => NeedsRoutedTeams(item.Kind))
            ? (await db.ReadRoutedTeamsAsync(personId, cancellationToken)).ToHashSet()
            : [];

        return new StandingContext(personId, reviewRounds, decisionRounds, pausedTasks, routedTeams);
    }

    private static (string? Asked, InboxItemStanding Standing) StandingOf(InboxItem item, StandingContext context) => item.Kind switch
    {
        NoticeKind.ReviewRequested or NoticeKind.ReviewDueSoon or NoticeKind.ReviewLate =>
            WaitingStandingOf(context.ReviewRounds[item.Id].Select(round => new RoundSummary(round.RoundId, round.DeliverableName, round.DueDate,
                !round.IsTaskClosed && !round.IsEnded && round.IsCurrent && round.IsReviewerAwaited))),
        NoticeKind.TeamReviewRequested or NoticeKind.TeamReviewDueSoon or NoticeKind.TeamReviewLate =>
            WaitingStandingOf(context.ReviewRounds[item.Id].Select(round => new RoundSummary(round.RoundId, round.DeliverableName, round.DueDate,
                !round.IsTaskClosed && !round.IsEnded && round.IsCurrent && round.IsDeliverableAwaited && round.TeamId is { } teamId
                && context.RoutedTeams.Contains(teamId) && round.AuthorId != context.PersonId))),
        NoticeKind.ReviewLateForAuthor =>
            InformationalStandingOf(context.ReviewRounds[item.Id].Select(round => new RoundSummary(round.RoundId, round.DeliverableName, round.DueDate, IsWaiting: false))),
        NoticeKind.DecisionRequested or NoticeKind.DecisionDueSoon or NoticeKind.DecisionLate =>
            WaitingStandingOf(context.DecisionRounds[item.Id].Select(round => new RoundSummary(round.RoundId, round.Question, round.AnswerBy,
                !round.IsTaskClosed && !round.IsEnded && !round.IsAnswered && round.DeciderId == context.PersonId))),
        NoticeKind.TeamDecisionRequested or NoticeKind.TeamDecisionDueSoon or NoticeKind.TeamDecisionLate =>
            WaitingStandingOf(context.DecisionRounds[item.Id].Select(round => new RoundSummary(round.RoundId, round.Question, round.AnswerBy,
                !round.IsTaskClosed && !round.IsEnded && !round.IsAnswered && round.TeamId is { } teamId
                && context.RoutedTeams.Contains(teamId) && round.AuthorId != context.PersonId))),
        NoticeKind.DecisionMade or NoticeKind.DecisionRevisionAsked or NoticeKind.ProposalDeclined or NoticeKind.DecisionLateForAuthor or NoticeKind.DecisionSuperseded
            or NoticeKind.DecisionStandsAgain =>
            InformationalStandingOf(context.DecisionRounds[item.Id].Select(round => new RoundSummary(round.RoundId, round.Question, round.AnswerBy, IsWaiting: false))),
        NoticeKind.Assigned => (null, item.Task is { ClosedAt: null } assigned && assigned.AssigneeId == context.PersonId
            ? new InboxItemStanding(context.PausedTasks.Contains(assigned.Id) ? null : assigned.DueDate)
            : SETTLED),
        NoticeKind.LandedInIntake or NoticeKind.TriageTargetPassed => (null,
            item.Task is { AssigneeId: null, ClosedAt: null, IsMilestone: false } waiting && item.TeamId is { } teamId && waiting.AssigneeTeamId == teamId && context.RoutedTeams.Contains(teamId)
                ? new InboxItemStanding(waiting.RequestedDate, IsRequestedDate: true)
                : SETTLED),
        _ => (null, default),
    };

    private static (string? Asked, InboxItemStanding Standing) WaitingStandingOf(IEnumerable<RoundSummary> rounds)
    {
        List<RoundSummary> ordered = rounds.OrderBy(round => round.DueDate).ThenBy(round => round.Id).ToList();
        List<RoundSummary> waiting = ordered.Where(round => round.IsWaiting).ToList();
        return waiting.Count > 0
            ? (NonEmpty(waiting[0].Label), new InboxItemStanding(waiting[0].DueDate, MoreCount: waiting.Count - 1))
            : (NonEmpty(ordered.FirstOrDefault().Label), SETTLED);
    }

    private static (string? Asked, InboxItemStanding Standing) InformationalStandingOf(IEnumerable<RoundSummary> rounds)
    {
        List<RoundSummary> ordered = rounds.OrderBy(round => round.DueDate).ThenBy(round => round.Id).ToList();
        return (NonEmpty(ordered.FirstOrDefault().Label), ordered.Count > 1 ? new InboxItemStanding(MoreCount: ordered.Count - 1) : default);
    }

    private static bool IsAboutReview(NoticeKind kind) => kind is NoticeKind.ReviewRequested or NoticeKind.ReviewDueSoon or NoticeKind.ReviewLate
        or NoticeKind.TeamReviewRequested or NoticeKind.TeamReviewDueSoon or NoticeKind.TeamReviewLate or NoticeKind.ReviewLateForAuthor;

    private static bool IsAboutDecision(NoticeKind kind) => kind is NoticeKind.DecisionRequested or NoticeKind.DecisionDueSoon or NoticeKind.DecisionLate
        or NoticeKind.TeamDecisionRequested or NoticeKind.TeamDecisionDueSoon or NoticeKind.TeamDecisionLate or NoticeKind.DecisionLateForAuthor
        or NoticeKind.DecisionMade or NoticeKind.DecisionRevisionAsked or NoticeKind.ProposalDeclined or NoticeKind.DecisionSuperseded or NoticeKind.DecisionStandsAgain;

    private static bool NeedsRoutedTeams(NoticeKind kind) => kind is NoticeKind.TeamReviewRequested or NoticeKind.TeamReviewDueSoon or NoticeKind.TeamReviewLate
        or NoticeKind.TeamDecisionRequested or NoticeKind.TeamDecisionDueSoon or NoticeKind.TeamDecisionLate or NoticeKind.LandedInIntake or NoticeKind.TriageTargetPassed;

    private static string? NonEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;

    private static ILookup<long, T> EmptyLookup<T>() => Enumerable.Empty<T>().ToLookup(_ => 0L);

    /// <summary>The wording of an item about an Access request, naming the item asked for only when <paramref name="isReadable" />.</summary>
    private static NoticeWording AccessWordingOf(InboxItem item, bool isReadable)
    {
        AccessRequest request = item.AccessRequest!;
        return new NoticeWording(item.Kind, item.Actor.NameAs(item.IsByAgent), Task: null, request.ItemTeam.Name, IsInDescription: false, Project: isReadable ? request.ItemName : null,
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

    private sealed record LinkedDecisionRound(long InboxItemId, long RoundId, string Question, DateOnly AnswerBy, bool IsEnded, bool IsAnswered, long? DeciderId, long? TeamId, long AuthorId, bool IsTaskClosed);

    private sealed record LinkedReviewRound(long InboxItemId, long RoundId, string DeliverableName, DateOnly DueDate, bool IsCurrent, bool IsEnded, bool IsDeliverableAwaited, long? TeamId, long AuthorId, bool IsTaskClosed, bool IsReviewerAwaited);

    private sealed record Placed(InboxItem Item, long? ProjectId, IReadOnlySet<AccessItem> ReadableAskedFor, StandingContext Context);

    private readonly record struct RoundSummary(long Id, string? Label, DateOnly DueDate, bool IsWaiting);

    private sealed record StandingContext(long PersonId, ILookup<long, LinkedReviewRound> ReviewRounds, ILookup<long, LinkedDecisionRound> DecisionRounds, HashSet<long> PausedTasks, HashSet<long> RoutedTeams);
}
