using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Infrastructure.Rules;

/// <summary>
///     Queues the check of the Rules a save concerns: those that name a section it removes, a Custom field or Tag it takes off a list or puts back, or a person whose teams, role in
///     one or account it changes, those of Intakes that ask for a Custom field by a name it adds or takes away, those of a project it completes or reopens, and those it switches on. Bulk changes are no saves.
/// </summary>
internal sealed class RuleCheckingInterceptor(Func<IRuleChecks> checks) : SaveChangesInterceptor
{
    public static RuleCheckingInterceptor Create(IServiceProvider provider) => new(provider.GetRequiredService<IRuleChecks>);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await checks().NoteAsync(cancellationToken);
        return await base.SavingChangesAsync(eventData, result, cancellationToken);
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
