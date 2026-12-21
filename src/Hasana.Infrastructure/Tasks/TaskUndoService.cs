using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskUndoService(
    IEnumerable<ITaskUndoPart> parts,
    IWorkChanges changes,
    ICurrentSession session,
    IChangeActor actor,
    TimeProvider clock) : ITaskUndoService, ITaskUndoCoordinator
{
    private readonly IReadOnlyList<ITaskUndoPart> _orderedParts = parts.OrderBy(part => part.UndoOrder).ToList();

    public Task UndoAsync(Guid undoToken, CancellationToken cancellationToken) =>
        UndoWithRefusalsAsync(undoToken, new UndoRefusals(Refusal.UndoExpired, Refusal.UndoNotYours), cancellationToken);

    public Task UndoDateChangeAsync(Guid undoToken, CancellationToken cancellationToken) =>
        UndoWithRefusalsAsync(undoToken, new UndoRefusals(Refusal.DateUndoExpired, Refusal.DateUndoNotYours), cancellationToken);

    public async Task CloseAsync(Guid undoToken, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        List<UndoPartInfo> found = await FindPartsAsync(undoToken, cancellationToken);
        if (found.Count == 0 || found[0].ActorId != me)
            return;

        long[] taskIds = found.SelectMany(info => info.TaskIds).Distinct().ToArray();
        await changes.ChangeTasksAsync(taskIds, async () =>
        {
            foreach (ITaskUndoPart part in _orderedParts)
                await part.SendHeldAsync(undoToken, cancellationToken);
        }, cancellationToken);
    }

    public async Task ExpireAsync(Guid undoToken, CancellationToken cancellationToken)
    {
        List<UndoPartInfo> found = await FindPartsAsync(undoToken, cancellationToken);
        if (found.Count == 0)
            return;

        long actorId = found[0].ActorId;
        long[] taskIds = found.SelectMany(info => info.TaskIds).Distinct().ToArray();
        await changes.ChangeTasksAsync(taskIds, async () =>
        {
            actor.RecordAs(actorId);
            foreach (ITaskUndoPart part in _orderedParts)
                await part.ExpireAsync(undoToken, cancellationToken);
        }, cancellationToken);
    }

    private async Task UndoWithRefusalsAsync(Guid undoToken, UndoRefusals refusals, CancellationToken cancellationToken)
    {
        long[] taskIds = await RequireOwnTaskIdsAsync(undoToken, refusals, cancellationToken);
        await changes.ChangeTasksAsync(taskIds, async () =>
        {
            await RequireOwnTaskIdsAsync(undoToken, refusals, cancellationToken);
            foreach (ITaskUndoPart part in _orderedParts)
            {
                await part.UndoAsync(undoToken, cancellationToken);
                await changes.SaveSoFarAsync(cancellationToken);
            }
        }, cancellationToken);
    }

    private async Task<long[]> RequireOwnTaskIdsAsync(Guid undoToken, UndoRefusals refusals, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<UndoPartInfo> found = (await FindPartsAsync(undoToken, cancellationToken)).Where(info => info.ExpiresAt > now).ToList();
        if (found.Count == 0)
            throw new RefusedException(refusals.Expired);

        if (found[0].ActorId != session.RequirePersonId())
            throw new RefusedException(refusals.NotYours);

        return found.SelectMany(info => info.TaskIds).Distinct().ToArray();
    }

    private async Task<List<UndoPartInfo>> FindPartsAsync(Guid token, CancellationToken cancellationToken)
    {
        List<UndoPartInfo> found = [];
        foreach (ITaskUndoPart part in _orderedParts)
        {
            if (await part.FindAsync(token, cancellationToken) is { } info)
                found.Add(info);
        }

        return found;
    }

    private readonly record struct UndoRefusals(Refusal Expired, Refusal NotYours);
}
