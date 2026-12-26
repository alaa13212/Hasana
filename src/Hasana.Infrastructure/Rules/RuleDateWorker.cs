using Hasana.Domain.Calendar;
using Hasana.Domain.Organisations;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

/// <summary>Starts, from six in the morning, the Rules whose day has come, those of the days since the last check among them.</summary>
internal sealed class RuleDateWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<RuleDateWorker> logger) : CalendarWorkerBase(scopes, clock, logger)
{
    private static readonly TimeOnly START_TIME = new(6, 0);

    protected override async Task CheckAsync(IServiceProvider services, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        IRuleDates dates = services.GetRequiredService<IRuleDates>();
        DateOnly last = calendar.TimeOfDay >= START_TIME ? calendar.Today : calendar.Today.AddDays(-1);
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        DateOnly first = organisation.RuleDatesCheckedFor ?? calendar.DayOf(organisation.SetUpAt);
        DaysToStart days = new(new DaySpan(first < last ? first : last, last), calendar);
        foreach (RuleTiming timing in await dates.ReadTimingsAsync(cancellationToken))
            await ForEachIdAsync(await dates.QueryTasksWaitingAsync(timing, days, cancellationToken), taskId => dates.StartAsync(taskId, days, cancellationToken), cancellationToken);

        await db.Organisations.Where(item => item.RuleDatesCheckedFor == null || item.RuleDatesCheckedFor < last)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.RuleDatesCheckedFor, last), cancellationToken);
    }
}
