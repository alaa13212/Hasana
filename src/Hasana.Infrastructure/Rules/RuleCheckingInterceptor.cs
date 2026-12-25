using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Rules;

/// <summary>Queues, with every save that takes away or brings back something Rules name, the check of those Rules.</summary>
internal sealed class RuleCheckingInterceptor(Func<IRuleChecks> checks) : SaveChangesInterceptor
{
    public static RuleCheckingInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<IRuleChecks>);

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        checks().Note();
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await checks().QueueNotedAsync(cancellationToken);
        return result;
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        checks().Forget();
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }
}
