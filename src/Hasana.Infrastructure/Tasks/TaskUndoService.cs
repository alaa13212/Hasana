using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskUndoService(
    HasanaDbContext db,
    IEnumerable<ITaskUndoPart> parts,
    IWorkChanges changes,
    ICurrentSession session,
    IChangeActor actor,
    IGatheredNotices gathered,
    TimeProvider clock) : ITaskUndoService, ITaskUndoCoordinator
{
    private readonly IReadOnlyList<ITaskUndoPart> _orderedParts = parts.OrderBy(part => part.UndoOrder).ToList();

    public Task UndoAsync(Guid undoToken, CancellationToken cancellationToken) =>
        UndoWithRuleAsync(undoToken, new UndoRule(Refusal.UndoExpired, Refusal.UndoNotYours, IsDatesOnly: false), cancellationToken);

    public async Task<int> UndoEachAsync(IReadOnlyList<Guid> undoTokens, CancellationToken cancellationToken)
    {
        int refusedCount = 0;
        foreach (Guid token in EachOnce(undoTokens).Reverse())
        {
            try
            {
                await UndoAsync(token, cancellationToken);
            }
            catch (RefusedException)
            {
                refusedCount++;
            }
        }

        return refusedCount;
    }

    public Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken) =>
        UndoWithRuleAsync(undoToken, new UndoRule(Refusal.DateUndoExpired, Refusal.DateUndoNotYours, IsDatesOnly: true), cancellationToken);

    public Task CloseAsync(Guid undoToken, CancellationToken cancellationToken) => CloseTogetherAsync([undoToken], cancellationToken);

    public Task CloseEachAsync(IReadOnlyList<Guid> undoTokens, CancellationToken cancellationToken) => CloseTogetherAsync(EachOnce(undoTokens).ToArray(), cancellationToken);

    public async Task ExpireAsync(Guid undoToken, CancellationToken cancellationToken)
    {
        List<FoundPart> found = await FindPartsAsync([undoToken], cancellationToken);
        if (found.Count == 0)
            return;

        long actorId = found[0].Info.ActorId;
        await changes.ChangeTasksAsync(TaskIdsOf(found), async () =>
        {
            actor.RecordAs(actorId);
            gathered.GoBackTo(found[0].Info.CauseId);
            foreach (ITaskUndoPart part in _orderedParts)
                await part.ExpireAsync(undoToken, cancellationToken);
        }, cancellationToken);
    }

    /// <summary><paramref name="undoTokens" /> with each once; refuses more than there are tasks in a Selection.</summary>
    private static IEnumerable<Guid> EachOnce(IReadOnlyList<Guid> undoTokens) =>
        undoTokens.Count <= SelectionLimits.MAX_COUNT ? undoTokens.Distinct() : throw new RefusedException(Refusal.TooManySelected);

    private async Task UndoWithRuleAsync(Guid undoToken, UndoRule rule, CancellationToken cancellationToken)
    {
        long[] taskIds = await RequireOwnTaskIdsAsync(undoToken, rule, cancellationToken);
        await changes.ChangeTasksAsync(taskIds, async () =>
        {
            await RequireOwnTaskIdsAsync(undoToken, rule, cancellationToken);
            HashSet<AskedTeam> before = await db.ReadTeamsOfOpenTasksAsync(taskIds, cancellationToken);
            foreach (ITaskUndoPart part in _orderedParts)
            {
                if (rule.IsDatesOnly && part.UndoOrder != TaskUndoOrder.Dates)
                    continue;

                await part.UndoAsync(undoToken, cancellationToken);
                await changes.SaveSoFarAsync(cancellationToken);
            }

            HashSet<AskedTeam> after = await db.ReadTeamsOfOpenTasksAsync(taskIds, cancellationToken);
            await db.RequireTeamsInUseAsync(after.Except(before).Select(work => work.TeamId), cancellationToken);
        }, cancellationToken);
    }

    private async Task<long[]> RequireOwnTaskIdsAsync(Guid undoToken, UndoRule rule, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<FoundPart> found = (await FindPartsAsync([undoToken], cancellationToken)).Where(item => item.Info.ExpiresAt > now).ToList();
        if (found.Count == 0 || rule.IsDatesOnly && found.Any(item => item.Part.UndoOrder != TaskUndoOrder.Dates))
            throw new RefusedException(rule.Expired);

        if (found[0].Info.ActorId != session.RequirePersonId())
            throw new RefusedException(rule.NotYours);

        return TaskIdsOf(found);
    }

    /// <summary>Sends the notices the caller's changes named by <paramref name="undoTokens" /> still hold, those of one cause in one change.</summary>
    private async Task CloseTogetherAsync(Guid[] undoTokens, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        List<FoundPart> found = await FindPartsAsync(undoTokens, cancellationToken);
        foreach (IGrouping<Guid?, FoundPart> cause in found.Where(item => item.Info.ActorId == me).GroupBy(item => item.Info.CauseId))
        {
            Guid[] closed = cause.Select(item => item.Info.Token).Distinct().ToArray();
            await changes.ChangeTasksAsync(TaskIdsOf(cause), async () =>
            {
                gathered.GoBackTo(cause.Key);
                foreach (ITaskUndoPart part in _orderedParts)
                    await part.SendHeldAsync(closed, cancellationToken);
            }, cancellationToken);
        }
    }

    private async Task<List<FoundPart>> FindPartsAsync(Guid[] tokens, CancellationToken cancellationToken)
    {
        List<FoundPart> found = [];
        foreach (ITaskUndoPart part in _orderedParts)
            found.AddRange((await part.FindAsync(tokens, cancellationToken)).Select(info => new FoundPart(part, info)));

        return found;
    }

    private static long[] TaskIdsOf(IEnumerable<FoundPart> found) => found.SelectMany(item => item.Info.TaskIds).Distinct().ToArray();

    private readonly record struct FoundPart(ITaskUndoPart Part, UndoPartInfo Info);

    private readonly record struct UndoRule(Refusal Expired, Refusal NotYours, bool IsDatesOnly);
}
