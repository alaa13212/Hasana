using Hasana.Application.AccessRequests;
using Hasana.Application.Agents;
using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Agents;

internal sealed class AgentGoalReader(HasanaDbContext db, IRichText richText, IGoalService goals, IGoalProgressService progress, IGoalConnectionService connections, IGoalStatusUpdateService statusUpdates, IAccessRequestService accessRequests) : IAgentGoalReader
{
    public async Task<AgentGoalDetail> GetGoalAsync(long goalId, long? statusUpdateId, CancellationToken cancellationToken)
    {
        GoalDetail detail = await goals.GetGoalAsync(goalId, cancellationToken);
        string stored = await db.Goals.Where(goal => goal.Id == goalId).Select(goal => goal.Description).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownGoal);
        GoalStatusUpdateList updates = await statusUpdates.GetStatusUpdatesAsync(goalId, cancellationToken);
        return AgentGoalDetail.From(detail, new AgentGoalReadout(
            (await richText.NameAllForAgentAsync([stored], isAddressKept: false, cancellationToken))[0],
            await progress.GetProgressAsync(goalId, cancellationToken),
            await connections.GetConnectionsAsync(goalId, cancellationToken),
            AgentHiddenItems.ListOf(await accessRequests.GetHiddenGoalItemsAsync(goalId, cancellationToken)),
            updates.Latest is { } latest ? await ShowAsync(latest, cancellationToken) : null,
            updates.Earlier,
            statusUpdateId is { } requested ? await ReadStatusUpdateAsync(goalId, requested, cancellationToken) : null));
    }

    private async Task<AgentGoalStatusUpdate> ReadStatusUpdateAsync(long goalId, long statusUpdateId, CancellationToken cancellationToken)
    {
        GoalStatusUpdateView view = await statusUpdates.GetStatusUpdateAsync(statusUpdateId, cancellationToken);
        return view.GoalId == goalId ? await ShowAsync(view, cancellationToken) : throw new RefusedException(Refusal.UnknownStatusUpdate);
    }

    private async Task<AgentGoalStatusUpdate> ShowAsync(GoalStatusUpdateView view, CancellationToken cancellationToken)
    {
        var stored = await db.GoalStatusUpdates.Where(update => update.Id == view.Summary.Id).Select(update => new { update.CurrentProgress, update.NextSteps }).SingleOrDefaultAsync(cancellationToken)
                     ?? throw new RefusedException(Refusal.UnknownStatusUpdate);
        IReadOnlyList<string> texts = await richText.NameAllForAgentAsync([stored.CurrentProgress, stored.NextSteps], isAddressKept: false, cancellationToken);
        return AgentGoalStatusUpdate.From(view, (texts[0], texts[1]));
    }
}
