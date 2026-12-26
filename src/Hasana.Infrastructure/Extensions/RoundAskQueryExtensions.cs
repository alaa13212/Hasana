using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class RoundAskQueryExtensions
{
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
}
