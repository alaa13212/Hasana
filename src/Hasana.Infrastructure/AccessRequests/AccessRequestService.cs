using System.Linq.Expressions;
using Hasana.Application.AccessRequests;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Inbox;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Portfolios;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.AccessRequests;

internal sealed class AccessRequestService(
    HasanaDbContext db,
    IVisibility visibility,
    IPortfolioAccess portfolios,
    IWorkChanges changes,
    IAccessRequestSettling settling,
    INoticeProducer notices,
    TimeProvider clock) : IAccessRequestService
{
    public async Task<IReadOnlyList<HiddenItemRow>> GetHiddenItemsAsync(long portfolioId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await portfolios.RequireReadAsync(portfolioId, cancellationToken);
        IQueryable<Project> readable = db.Projects.Where(scope.Projects);
        IQueryable<PortfolioItem> listed = db.PortfolioItems.Where(item => item.PortfolioId == portfolioId);
        List<PortfolioItem> hidden = await listed.AsNoTracking().Include(item => item.Project.Team)
            .Where(item => !readable.Any(project => project.Id == item.ProjectId)).OrderBy(item => item.Id).ToListAsync(cancellationToken);
        List<long?> requested = await OpenOf(scope.PersonId).Where(request => listed.Any(item => item.ProjectId == request.ProjectId))
            .Select(request => request.ProjectId).ToListAsync(cancellationToken);
        return hidden.Select(item => HiddenItemRow.OfProject(item.Project, requested.Contains(item.ProjectId))).ToList();
    }

    public async Task RequestAsync(AccessRequestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        AccessItem item = form.Item;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long teamId = await OwningTeamOfAsync(item, cancellationToken) ?? throw new RefusedException(UnknownOf(item));
        if (await settling.MayReadAsync(scope, item, cancellationToken))
            throw new RefusedException(Refusal.AccessNotNeeded);

        await changes.ChangeTogetherAsync(async () =>
        {
            if (await OpenOf(scope.PersonId).AnyAsync(AskingFor(item), cancellationToken))
                throw new RefusedException(Refusal.AccessRequestAlreadyOpen);

            AccessRequest request = AccessRequest.For(item, new AccessAct(scope.PersonId, clock.GetUtcNow()));
            db.AccessRequests.Add(request);
            await changes.SaveSoFarAsync(cancellationToken);
            await notices.ProduceAccessRequestedAsync(request, teamId, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task GrantAsync(long requestId, CancellationToken cancellationToken) =>
        AnswerAsync(requestId, async (request, answer) =>
        {
            request.Grant(answer);
            long personId = request.RequesterId;
            if (request.ProjectId is { } projectId)
            {
                if (!await db.ProjectMembers.AnyAsync(member => member.ProjectId == projectId && member.PersonId == personId, cancellationToken))
                    db.ProjectMembers.Add(new ProjectMember { ProjectId = projectId, PersonId = personId });

                return;
            }

            long portfolioId = request.PortfolioId!.Value;
            if (!await db.PortfolioMembers.AnyAsync(member => member.PortfolioId == portfolioId && member.PersonId == personId, cancellationToken))
                db.PortfolioMembers.Add(new PortfolioMember { PortfolioId = portfolioId, PersonId = personId });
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

    private static Refusal UnknownOf(AccessItem item) => item.Kind == AccessItemKind.Project ? Refusal.UnknownProject : Refusal.UnknownPortfolio;

    /// <summary>The requests asking for <paramref name="item" />.</summary>
    private static Expression<Func<AccessRequest, bool>> AskingFor(AccessItem item) => item.Kind == AccessItemKind.Project
        ? request => request.ProjectId == item.Id
        : request => request.PortfolioId == item.Id;

    /// <summary>The open requests of the person with <paramref name="requesterId" />.</summary>
    private IQueryable<AccessRequest> OpenOf(long requesterId) =>
        db.AccessRequests.Where(request => request.RequesterId == requesterId && request.State == AccessRequestState.Open);

    /// <summary>The id of the team owning <paramref name="item" />; null when it does not exist.</summary>
    private Task<long?> OwningTeamOfAsync(AccessItem item, CancellationToken cancellationToken) => item.Kind == AccessItemKind.Project
        ? db.Projects.Where(project => project.Id == item.Id).Select(project => (long?)project.TeamId).SingleOrDefaultAsync(cancellationToken)
        : db.Portfolios.Where(portfolio => portfolio.Id == item.Id).Select(portfolio => (long?)portfolio.TeamId).SingleOrDefaultAsync(cancellationToken);

    /// <summary>
    ///     Runs <paramref name="answer" /> on the open request with <paramref name="requestId" /> while holding it and its item, makes it stop being new for
    ///     everyone told of it and tells the requester; refuses unless the caller is asked to answer for the owning team and the request is still open.
    /// </summary>
    private async Task AnswerAsync(long requestId, Func<AccessRequest, AccessAct, Task> answer, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        await settling.SettleAsync(scope.PersonId, cancellationToken);
        AccessRequest found = await db.AccessRequests.AsNoTracking().SingleOrDefaultAsync(request => request.Id == requestId, cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownAccessRequest);
        long teamId = await OwningTeamOfAsync(found.Item, cancellationToken) ?? throw new RefusedException(Refusal.UnknownAccessRequest);
        if (!(await db.ReadRoutersAsync([teamId], exceptPersonId: null, cancellationToken))[teamId].Contains(scope.PersonId))
            throw new RefusedException(Refusal.UnknownAccessRequest);

        await HoldingAsync(found.Item, async () =>
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM access_requests WHERE id = {requestId} FOR NO KEY UPDATE", cancellationToken);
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

    /// <summary>Runs <paramref name="decide" /> while holding <paramref name="item" />, then saves.</summary>
    private Task HoldingAsync(AccessItem item, Func<Task> decide, CancellationToken cancellationToken) => item.Kind == AccessItemKind.Project
        ? changes.ChangeOnProjectAsync(item.Id, decide, cancellationToken)
        : db.ChangeHoldingPortfolioAsync(item.Id, async () =>
        {
            db.ChangeTracker.Clear();
            await decide();
            await changes.SaveSoFarAsync(cancellationToken);
        });
}
