using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class SupersededDecisions(HasanaDbContext db, IVisibility visibility, IProjectActivityLog activity, ISupersedingNotices notices) : ISupersededDecisions
{
    public async Task<SupersedingPlan> PlanAsync(RecordedDecision decision, RecordedDecisionContentBase form, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<long> decisionIds = form.SupersededDecisionIds.Distinct().ToList();
        List<long> requestIds = form.SupersededRequestIds.Distinct().ToList();
        long[] linkedTaskIds = decision.Supersedes.Where(link => link.Request is not null).Select(link => link.Request!.TaskId).ToArray();
        HashSet<long> readableTaskIds = (await db.Tasks.Where(scope.Tasks).Where(task => linkedTaskIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        List<SupersededDecision> removed = decision.Supersedes.Where(link =>
            link.EarlierDecisionId is { } earlierId ? !decisionIds.Contains(earlierId)
            : link.Request is { } request && readableTaskIds.Contains(request.TaskId) && !requestIds.Contains(request.Id)).ToList();
        List<long> addedDecisionIds = decisionIds.Where(id => decision.Supersedes.All(link => link.EarlierDecisionId != id)).ToList();
        List<long> addedRequestIds = requestIds.Where(id => decision.Supersedes.All(link => link.RequestId != id)).ToList();
        if (decision.Supersedes.Count - removed.Count + addedDecisionIds.Count + addedRequestIds.Count > RecordedDecisionContentBase.MAX_SUPERSEDED)
            throw new RefusedException(Refusal.TooManyRecordedDecisionLinks);

        List<SupersededDecision> added =
        [
            .. (await RequireStandingDecisionsAsync(decision, addedDecisionIds, cancellationToken)).Select(earlier => new SupersededDecision { EarlierDecision = earlier }),
            .. (await RequireStandingRequestsAsync(decision.ProjectId, addedRequestIds, cancellationToken)).Select(request => new SupersededDecision { Request = request }),
        ];
        return new SupersedingPlan(added, removed);
    }

    public async Task ApplyAsync(RecordedDecision decision, SupersedingPlan plan, CancellationToken cancellationToken)
    {
        decision.Supersedes.RemoveAll(plan.Removed.Contains);
        decision.Supersedes.AddRange(plan.Added);
        if (decision.IsWithdrawn)
            return;

        foreach (SupersededDecision link in plan.Added)
            activity.Record(decision.ProjectId, new ProjectActivityChange(ProjectActivityKind.DecisionSuperseded) { FromLabelOrName = link.EarlierDecision?.What, ToLabelOrName = decision.What });

        await notices.TellAsync(plan.Added, isStandingAgain: false, cancellationToken);
        await notices.TellAsync(await WithoutOtherSupersedingAsync(decision, plan.Removed, cancellationToken), isStandingAgain: true, cancellationToken);
    }

    public Task<IReadOnlyList<SupersededDecision>> SoleAsync(RecordedDecision decision, CancellationToken cancellationToken) =>
        WithoutOtherSupersedingAsync(decision, decision.Supersedes, cancellationToken);

    public async Task<IReadOnlyList<SupersededDecision>> DropSupersededElsewhereAsync(RecordedDecision decision, CancellationToken cancellationToken)
    {
        IReadOnlyList<SupersededDecision> sole = await SoleAsync(decision, cancellationToken);
        List<SupersededDecision> dropped = decision.Supersedes.Except(sole).ToList();
        decision.Supersedes.RemoveAll(dropped.Contains);
        return dropped;
    }

    /// <summary>The <paramref name="links" /> of <paramref name="decision" /> to decisions that no other Recorded decision, not withdrawn, supersedes.</summary>
    private async Task<IReadOnlyList<SupersededDecision>> WithoutOtherSupersedingAsync(RecordedDecision decision, IReadOnlyList<SupersededDecision> links, CancellationToken cancellationToken)
    {
        long[] decisionIds = links.Select(link => link.EarlierDecisionId).OfType<long>().ToArray();
        long[] requestIds = links.Select(link => link.RequestId).OfType<long>().ToArray();
        List<SupersededDecision> others = await db.SupersededDecisions.AsNoTracking()
            .Where(link => link.DecisionId != decision.Id && link.Decision.WithdrawnAt == null
                           && ((link.EarlierDecisionId != null && decisionIds.Contains(link.EarlierDecisionId.Value)) || (link.RequestId != null && requestIds.Contains(link.RequestId.Value))))
            .ToListAsync(cancellationToken);
        return links.Where(link => !others.Any(other => (other.EarlierDecisionId is not null && other.EarlierDecisionId == link.EarlierDecisionId)
                                                        || (other.RequestId is not null && other.RequestId == link.RequestId))).ToList();
    }

    /// <summary>The Recorded decisions with <paramref name="ids" />, refused unless each is another standing decision on the project of <paramref name="decision" /> that does not supersede it along a chain.</summary>
    private async Task<List<RecordedDecision>> RequireStandingDecisionsAsync(RecordedDecision decision, List<long> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return [];

        List<RecordedDecision> found = await db.RecordedDecisions
            .Where(earlier => ids.Contains(earlier.Id) && earlier.ProjectId == decision.ProjectId && earlier.Id != decision.Id)
            .ToListAsync(cancellationToken);
        if (found.Count != ids.Count)
            throw new RefusedException(Refusal.UnknownSupersededDecision);

        if (found.Any(earlier => earlier.IsWithdrawn) || await db.RecordedDecisions.Where(earlier => ids.Contains(earlier.Id)).Superseded().AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.SupersededDecisionNotStanding);

        if (decision.Id != 0 && (await SupersedingChainAsync(decision.Id, cancellationToken)).Overlaps(ids))
            throw new RefusedException(Refusal.SupersedingLoop);

        return found;
    }

    /// <summary>The ids of the Recorded decisions that supersede the one with <paramref name="decisionId" />, directly or along a chain.</summary>
    private async Task<HashSet<long>> SupersedingChainAsync(long decisionId, CancellationToken cancellationToken)
    {
        HashSet<long> chain = [];
        long[] frontier = [decisionId];
        while (frontier.Length > 0)
        {
            long[] reached = frontier;
            frontier = (await db.SupersededDecisions.Where(link => link.EarlierDecisionId != null && reached.Contains(link.EarlierDecisionId.Value))
                    .Select(link => link.DecisionId).Distinct().ToListAsync(cancellationToken))
                .Where(chain.Add).ToArray();
        }

        return chain;
    }

    /// <summary>The decided Decision requests with <paramref name="ids" />, read with their rounds and tasks, refused unless each is a standing Decision of the project the caller may read.</summary>
    private async Task<List<DecisionRequest>> RequireStandingRequestsAsync(long projectId, List<long> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return [];

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        IQueryable<long> decidedIds = db.ProjectDecisionRounds(projectId).Where(round => readable.Any(task => task.Id == round.Request.TaskId)).Select(round => round.RequestId);
        List<DecisionRequest> found = await db.DecisionRequests
            .Include(request => request.Rounds)
            .Include(request => request.Task)
            .Where(request => ids.Contains(request.Id) && decidedIds.Contains(request.Id))
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        if (found.Count != ids.Count)
            throw new RefusedException(Refusal.UnknownSupersededDecision);

        return await db.DecisionRequests.Where(request => ids.Contains(request.Id)).Superseded().AnyAsync(cancellationToken)
            ? throw new RefusedException(Refusal.SupersededDecisionNotStanding)
            : found;
    }
}
