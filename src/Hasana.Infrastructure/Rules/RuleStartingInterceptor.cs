using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Rules;

/// <summary>Queues, with every save that changes tasks, the Rules it starts.</summary>
internal sealed class RuleStartingInterceptor(Func<IRuleTriggers> triggers) : SaveChangesInterceptor
{
    public static RuleStartingInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<IRuleTriggers>);

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        triggers().Note();
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await triggers().QueueAsync(cancellationToken);
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        triggers().Forget();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
