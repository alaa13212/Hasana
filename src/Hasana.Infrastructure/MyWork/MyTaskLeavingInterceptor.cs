using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Notes the tasks that any save takes off people's My Tasks or brings to them.</summary>
internal sealed class MyTaskLeavingInterceptor(Func<IMyTaskLeavings> leavings) : SaveChangesInterceptor
{
    /// <summary>What the saves begun and not yet noted change: one save, and those that another interceptor makes once it is written.</summary>
    private MyTaskHolderChange _change = new();

    public static MyTaskLeavingInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<IMyTaskLeavings>);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _change.Add(eventData.Context!.ChangeTracker);
        await leavings().PrepareAsync(_change, cancellationToken);
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (_change.IsEmpty)
            return result;

        MyTaskHolderChange change = _change;
        _change = new MyTaskHolderChange();
        await leavings().NoteAsync(change, cancellationToken);
        await eventData.Context!.SaveChangesAsync(cancellationToken);
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _change = new MyTaskHolderChange();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
