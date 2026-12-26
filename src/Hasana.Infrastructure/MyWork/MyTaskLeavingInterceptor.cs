using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Notes the tasks that any save takes off people's My Tasks or brings to them.</summary>
internal sealed class MyTaskLeavingInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await eventData.Scoped<IMyTaskLeavings>().PrepareAsync(cancellationToken);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (await eventData.Scoped<IMyTaskLeavings>().NoteAsync(cancellationToken))
            await eventData.Context!.SaveChangesAsync(cancellationToken);

        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        eventData.Scoped<IMyTaskLeavings>().Forget();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
