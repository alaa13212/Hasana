using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Domain.Deletion;

namespace Hasana.Infrastructure.Deletion;

internal sealed class Purges(IDeletedKinds kinds, TimeProvider clock) : IPurges
{
    public async Task PurgeAsync(DeletedItemForm form, CancellationToken cancellationToken)
    {
        if (!await kinds.Of(form.Kind).PurgeAsync(new PurgeTarget(form.Id, null), cancellationToken))
            throw new RefusedException(Refusal.UnknownDeletedItem);
    }

    public async Task<IReadOnlyList<PurgeFailure>> PurgeExpiredAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset cutOff = DeletionRetention.CutOff(clock.GetUtcNow());
        List<PurgeFailure> failures = new();
        foreach (IDeletedKindHandler handler in kinds.All)
        {
            foreach (long id in await handler.ExpiredAsync(cutOff, cancellationToken))
            {
                try
                {
                    await handler.PurgeAsync(new PurgeTarget(id, cutOff), cancellationToken);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    failures.Add(new PurgeFailure(handler.Kind, id, exception));
                }
            }
        }

        return failures;
    }
}
