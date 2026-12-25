using System.Linq.Expressions;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class RoundAskQueryExtensions
{
    /// <summary>How many asks are read at once.</summary>
    private const int ASKS_PER_PAGE = 1000;

    /// <summary>Those of <paramref name="asks" /> made in Hasana from <paramref name="from" /> until before <paramref name="until" />, on tasks not deleted.</summary>
    public static IQueryable<RoundAsk> AskedIn(this IQueryable<RoundAsk> asks, DateTimeOffset from, DateTimeOffset until) =>
        asks.Where(ask => !ask.IsFromImport && ask.Task.DeletedAt == null && ask.AskedAt >= from && ask.AskedAt < until);

    /// <summary>Every ask with the team that has its task.</summary>
    public static IQueryable<HeldAsk> HeldAsks(this HasanaDbContext db) => db.RoundAsks.Select(ask => new HeldAsk
    {
        Ask = ask,
        TeamId = db.TaskActivities
            .Where(entry => entry.TaskId == ask.TaskId && entry.AssigneeTeamId != null
                            && (entry.At <= ask.AskedAt || db.RoundAsks.Any(part => (part.Id == ask.Id || part.FirstAskId == ask.Id) && (part.EndedAt == null || part.EndedAt > entry.At))))
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id)
            .Select(entry => entry.AssigneeTeamId).FirstOrDefault() ?? ask.Task.Project.TeamId,
    });

    /// <summary>What <paramref name="readingOf" /> makes of each of <paramref name="asks" />, by id and read in pages, where <paramref name="idOf" /> finds the id of the ask a reading is of.</summary>
    public static async Task<List<TReading>> ReadInPagesAsync<TReading>(this IQueryable<RoundAsk> asks, Expression<Func<RoundAsk, TReading>> readingOf, Func<TReading, long> idOf, CancellationToken cancellationToken)
    {
        List<TReading> page = await ReadAfterAsync(0);
        List<TReading> readings = [.. page];
        while (page.Count == ASKS_PER_PAGE)
        {
            page = await ReadAfterAsync(idOf(page[^1]));
            readings.AddRange(page);
        }

        return readings;

        Task<List<TReading>> ReadAfterAsync(long after) =>
            asks.Where(ask => ask.Id > after).OrderBy(ask => ask.Id).Select(readingOf).Take(ASKS_PER_PAGE).ToListAsync(cancellationToken);
    }
}
