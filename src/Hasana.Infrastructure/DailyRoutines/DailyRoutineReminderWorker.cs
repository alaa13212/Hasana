using Hasana.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>Sends the reminders of the Daily routine once their time has come, checking every half minute.</summary>
internal sealed class DailyRoutineReminderWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DailyRoutineReminderWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    private static readonly TimeSpan HALF_MINUTE = TimeSpan.FromSeconds(30);

    protected override TimeSpan CheckInterval => HALF_MINUTE;

    protected override Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken) =>
        services.GetRequiredService<IDailyRoutineReminders>().QueueDueAsync(cancellationToken);
}
