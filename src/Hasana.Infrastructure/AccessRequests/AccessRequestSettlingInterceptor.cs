using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.AccessRequests;

/// <summary>
///     Closes the open Access requests a save lets their requesters read, whatever makes it: a team membership it adds or changes, a workspace admin it names or a
///     team it moves. Runs once the save is written, so the requesters' standing reads as it now is, and saves the closing itself.
/// </summary>
internal sealed class AccessRequestSettlingInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        eventData.Scoped<IAccessRequestSettling>().Note();
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (await eventData.Scoped<IAccessRequestSettling>().SettleNotedAsync(cancellationToken))
            await eventData.Context!.SaveChangesAsync(cancellationToken);

        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        eventData.Scoped<IAccessRequestSettling>().Forget();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
