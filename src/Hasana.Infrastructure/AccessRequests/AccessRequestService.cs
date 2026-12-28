using Hasana.Application.AccessRequests;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Portfolios;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AccessRequests;

internal sealed class AccessRequestService(
    HasanaDbContext db,
    IVisibility visibility,
    IPortfolioAccess portfolios,
    IGoalAccess goals,
    IWorkChanges changes,
    IItemMembers members,
    INoticeProducer notices,
    TimeProvider clock) : IAccessRequestService
{
    public async Task<IReadOnlyList<HiddenItemRow>> GetHiddenItemsAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await portfolios.RequireReadAsync(portfolioId, cancellationToken);
        return await RowsOfAsync(portfolios.HiddenItemsOf(portfolioId, scope), scope.PersonId, cancellationToken);
    }

    public async Task<IReadOnlyList<HiddenItemRow>> GetHiddenGoalItemsAsync(long goalId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await goals.RequireReadAsync(goalId, cancellationToken);
        return await RowsOfAsync(goals.HiddenItemsOf(goalId, scope), scope.PersonId, cancellationToken);
    }

    public async Task RequestAsync(AccessRequestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        AccessItem item = form.Item;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await HoldingAsync(new AccessAsk(item, scope.PersonId), async () =>
        {
            await RequireActiveAsync(scope.PersonId, cancellationToken);
            ItemOwner owner = await OwnerOfAsync(item, cancellationToken) ?? throw new RefusedException(UnknownOf(item));
            if ((await visibility.ReadableAmongAsync(scope, [item], cancellationToken)).Contains(item))
                throw new RefusedException(Refusal.AccessNotNeeded);
            if (!await IsListedToAsync(scope, item, cancellationToken))
                throw new RefusedException(UnknownOf(item));

            if (await OpenOf(scope.PersonId).AnyAsync(AccessRequest.AskingFor(item), cancellationToken))
                throw new RefusedException(Refusal.AccessRequestAlreadyOpen);

            AccessRequest request = AccessRequest.For(item, new AccessAct(scope.PersonId, clock.GetUtcNow()));
            db.AccessRequests.Add(request);
            await changes.SaveSoFarAsync(cancellationToken);
            await notices.ProduceAccessRequestedAsync(request, owner.TeamId, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task GrantAsync(long requestId, CancellationToken cancellationToken) =>
        AnswerAsync(requestId, async (request, answer) =>
        {
            await RequireActiveAsync(request.RequesterId, cancellationToken);
            request.Grant(answer);
            await members.AddAsync(request.Item, request.RequesterId, cancellationToken);
        }, cancellationToken);

    public async Task DeclineAsync(AccessDeclineForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await AnswerAsync(form.RequestId, (request, answer) =>
        {
            request.Decline(answer, form.Reason);
            return Task.CompletedTask;
        }, cancellationToken);
    }

    /// <summary>The refusal for an item that does not exist or that no portfolio or goal the caller may read lists, which are told apart from neither.</summary>
    private static Refusal UnknownOf(AccessItem item) => item.Kind switch
    {
        AccessItemKind.Project => Refusal.UnknownProject,
        AccessItemKind.Portfolio => Refusal.UnknownPortfolio,
        AccessItemKind.Goal => Refusal.UnknownGoal,
        _ => throw new ArgumentOutOfRangeException(nameof(item), item.Kind, null),
    };

    /// <summary>The rows of <paramref name="hidden" />, in the order the items were added, marking those the person with <paramref name="personId" /> asks for.</summary>
    private async Task<IReadOnlyList<HiddenItemRow>> RowsOfAsync(IQueryable<HiddenListing> hidden, long personId, CancellationToken cancellationToken)
    {
        List<HiddenListing> listings = await hidden.OrderBy(listing => listing.Id).ToListAsync(cancellationToken);
        List<AccessRequest> requested = await OpenOf(personId).AsNoTracking()
            .Where(request => hidden.Any(listing => listing.ProjectId == request.ProjectId && listing.PortfolioId == request.PortfolioId && listing.GoalId == request.GoalId)).ToListAsync(cancellationToken);
        HashSet<AccessItem> requestedItems = requested.Select(request => request.Item).ToHashSet();
        return listings.Select(listing => HiddenItemRow.From(listing, requestedItems)).ToList();
    }

    /// <summary>Whether a goal or portfolio the reader with <paramref name="scope" /> may read lists <paramref name="item" />, the only places an item they may not read shows.</summary>
    private async Task<bool> IsListedToAsync(ReadScope scope, AccessItem item, CancellationToken cancellationToken)
    {
        IQueryable<Portfolio> readable = db.Portfolios.Where(scope.Portfolios);
        IQueryable<Goal> readableGoals = db.Goals.Where(scope.Goals);
        long? projectId = item.ProjectId;
        long? portfolioId = item.PortfolioId;
        long? goalId = item.GoalId;
        return await db.GoalConnections.AnyAsync(connection => connection.ProjectId == projectId && connection.PortfolioId == portfolioId && connection.SubgoalId == goalId
                                                               && readableGoals.Any(goal => goal.Id == connection.GoalId), cancellationToken)
               || await db.PortfolioItems.AnyAsync(listing => listing.ProjectId == projectId && listing.NestedPortfolioId == portfolioId
                                                     && readable.Any(portfolio => portfolio.Id == listing.PortfolioId), cancellationToken);
    }

    /// <summary>The open requests of the person with <paramref name="requesterId" />.</summary>
    private IQueryable<AccessRequest> OpenOf(long requesterId) =>
        db.AccessRequests.Where(request => request.RequesterId == requesterId && request.State == AccessRequestState.Open);

    /// <summary>What <paramref name="item" /> belongs to; null when it does not exist.</summary>
    private async Task<ItemOwner?> OwnerOfAsync(AccessItem item, CancellationToken cancellationToken)
    {
        List<long?> teamIds = await db.Projects.Where(project => project.Id == item.ProjectId).Select(project => (long?)project.TeamId)
            .Concat(db.Portfolios.Where(portfolio => portfolio.Id == item.PortfolioId).Select(portfolio => (long?)portfolio.TeamId))
            .Concat(db.Goals.Where(goal => goal.Id == item.GoalId).Select(goal => goal.TeamId))
            .ToListAsync(cancellationToken);
        return teamIds is [var teamId] ? new ItemOwner(teamId) : null;
    }

    /// <summary>
    ///     Runs <paramref name="answer" /> on the open request with <paramref name="requestId" /> while holding it, its item and its requester, makes it stop being new for
    ///     everyone told of it and tells the requester; refuses unless the caller is asked to answer for the item and the request is still open.
    /// </summary>
    private async Task AnswerAsync(long requestId, Func<AccessRequest, AccessAct, Task> answer, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        AccessRequest found = await db.AccessRequests.AsNoTracking().SingleOrDefaultAsync(request => request.Id == requestId, cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownAccessRequest);
        await RequireAnswererAsync(found.Item, scope.PersonId, cancellationToken);
        await HoldingAsync(new AccessAsk(found.Item, found.RequesterId), async () =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM access_requests WHERE id = {requestId} FOR NO KEY UPDATE", cancellationToken);
            await RequireAnswererAsync(found.Item, scope.PersonId, cancellationToken);
            AccessRequest request = await db.AccessRequests.SingleAsync(candidate => candidate.Id == requestId, cancellationToken);
            if (!request.IsOpen)
                throw new RefusedException(Refusal.AccessRequestClosed);

            DateTimeOffset now = clock.GetUtcNow();
            await answer(request, new AccessAct(scope.PersonId, now));
            foreach (InboxItem told in await db.InboxItems.Where(item => item.AccessRequestId == requestId && item.SeenAt == null).ToListAsync(cancellationToken))
                told.MarkSeen(now);

            await notices.ProduceAccessAnsweredAsync(request, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Refuses with <see cref="Refusal.PersonDeactivated" /> unless the person with <paramref name="personId" /> is active.</summary>
    private async Task RequireActiveAsync(long personId, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.PersonDeactivated);
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownAccessRequest" /> unless the person with <paramref name="personId" /> is asked to answer for <paramref name="item" />.</summary>
    private async Task RequireAnswererAsync(AccessItem item, long personId, CancellationToken cancellationToken)
    {
        ItemOwner owner = await OwnerOfAsync(item, cancellationToken) ?? throw new RefusedException(Refusal.UnknownAccessRequest);
        if (!(await db.ReadRoutersOrAdminsAsync(owner.TeamId, exceptPersonId: null, cancellationToken)).Contains(personId))
            throw new RefusedException(Refusal.UnknownAccessRequest);
    }

    /// <summary>
    ///     Runs <paramref name="decide" /> while holding the item and the requester of <paramref name="ask" />, the requester before a goal and after a project or portfolio, then
    ///     saves; projects, portfolios and goals each have their own change path.
    /// </summary>
    private Task HoldingAsync(AccessAsk ask, Func<Task> decide, CancellationToken cancellationToken)
    {
        AccessItem item = ask.Item;
        return item.Kind switch
        {
            AccessItemKind.Project => changes.ChangeOnProjectAsync(item.Id, () => HoldingRequesterAsync(DecideAsync), cancellationToken),
            AccessItemKind.Portfolio => db.ChangeHoldingPortfolioAsync(item.Id, () => HoldingRequesterAsync(DecideAsync)),
            AccessItemKind.Goal => db.ChangeTogetherAsync(() => HoldingRequesterAsync(() => db.ChangeHoldingGoalAsync(item.Id, DecideAsync))),
            _ => throw new ArgumentOutOfRangeException(nameof(ask), item.Kind, null),
        };

        async Task HoldingRequesterAsync(Func<Task> next)
        {
            await db.HoldPersonSharedAsync(ask.RequesterId, cancellationToken);
            await next();
        }

        async Task DecideAsync()
        {
            db.ChangeTracker.Clear();
            await decide();
            await changes.SaveSoFarAsync(cancellationToken);
        }
    }

    /// <summary>Who asks for an item: the person with <paramref name="RequesterId" />.</summary>
    private readonly record struct AccessAsk(AccessItem Item, long RequesterId);

    /// <summary>What an item belongs to: the team with <paramref name="TeamId" />, or the Organisation when it is null.</summary>
    private sealed record ItemOwner(long? TeamId);
}
