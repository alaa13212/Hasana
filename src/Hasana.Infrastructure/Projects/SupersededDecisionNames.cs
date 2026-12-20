using Hasana.Application.Decisions;
using Hasana.Application.Visibility;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class SupersededDecisionNames(HasanaDbContext db, IVisibility visibility) : ISupersededDecisionNames
{
    public async Task<SupersededNames> ReadAsync(IReadOnlyCollection<long> decisionIds, IReadOnlyCollection<long> requestIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, SupersededDecisionView> decisions = decisionIds.Count == 0
            ? new Dictionary<long, SupersededDecisionView>()
            : await db.RecordedDecisions.Where(decision => decisionIds.Contains(decision.Id))
                .ToDictionaryAsync(decision => decision.Id, decision => SupersededDecisionView.OfDecision(decision.Id, decision.What), cancellationToken);
        IQueryable<long> readableTaskIds = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        Dictionary<long, SupersededDecisionView> requests = requestIds.Count == 0
            ? new Dictionary<long, SupersededDecisionView>()
            : await db.DecisionRequests.AsNoTracking()
                .Include(request => request.Rounds)
                .Include(request => request.Task)
                .Where(request => requestIds.Contains(request.Id) && readableTaskIds.Contains(request.TaskId))
                .AsSplitQuery()
                .ToDictionaryAsync(request => request.Id, SupersededDecisionView.From, cancellationToken);
        return new SupersededNames(id => decisions.GetValueOrDefault(id) ?? SupersededDecisionView.Private, id => requests.GetValueOrDefault(id) ?? SupersededDecisionView.Private);
    }
}
