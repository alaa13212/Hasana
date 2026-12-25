using System.Linq.Expressions;
using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class RoundAskQueryExtensions
{
    /// <summary>How many asks are read at once.</summary>
    private const int ASKS_PER_PAGE = 1000;

    /// <summary>Those of <paramref name="asks" /> made in Hasana from <paramref name="from" /> until before <paramref name="until" />, on tasks not deleted.</summary>
    public static IQueryable<RoundAsk> AskedIn(this IQueryable<RoundAsk> asks, DateTimeOffset from, DateTimeOffset until) =>
        asks.Where(ask => !ask.IsFromImport && ask.Task.DeletedAt == null && ask.AskedAt >= from && ask.AskedAt < until);

    /// <summary>What <paramref name="readingOf" /> makes of each of <paramref name="asks" />, by id and read in pages, where <paramref name="idOf" /> finds the id of the ask a reading is of.</summary>
    public static async Task<List<TReading>> ReadInPagesAsync<TReading>(this IQueryable<RoundAsk> asks, Expression<Func<RoundAsk, TReading>> readingOf, Func<TReading, long> idOf, CancellationToken cancellationToken)
    {
        List<TReading> readings = new();
        for (long after = 0; ;)
        {
            long last = after;
            List<TReading> page = await asks.Where(ask => ask.Id > last).OrderBy(ask => ask.Id).Select(readingOf).Take(ASKS_PER_PAGE).ToListAsync(cancellationToken);
            readings.AddRange(page);
            if (page.Count < ASKS_PER_PAGE)
                return readings;

            after = idOf(page[^1]);
        }
    }
}
