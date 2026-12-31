using Hasana.Domain.Calendar;
using Hasana.Domain.DailyRoutines;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>Ends today's Daily routine of each person who has it open once no step of it is left, every minute.</summary>
internal sealed class OpenDailyRoutineWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OpenDailyRoutineWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    private static readonly TimeSpan MINUTE = TimeSpan.FromMinutes(1);

    protected override TimeSpan CheckInterval => MINUTE;

    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        IDailyRoutineKeeper keeper = services.GetRequiredService<IDailyRoutineKeeper>();
        DateOnly today = calendar.Today;
        IQueryable<long> openTo = db.DailyRoutineDays
            .Where(day => day.Day == today && day.Outcome == DailyRoutineOutcome.Open && db.Organisations.Any(organisation => organisation.IsDailyRoutineOn))
            .Select(day => day.PersonId);
        await ForEachIdAsync(openTo, async personId =>
        {
            try
            {
                await keeper.FinishIfDoneAsync(personId, cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "Daily routine: finding out whether it is done failed for PersonId={PersonId}; it is tried again at the next check.", personId);
                db.ChangeTracker.Clear();
            }
        }, cancellationToken);
    }
}
