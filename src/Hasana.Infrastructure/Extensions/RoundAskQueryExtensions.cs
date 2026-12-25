using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Extensions;

internal static class RoundAskQueryExtensions
{
    /// <summary>Those of <paramref name="asks" /> made in Hasana from <paramref name="from" /> until before <paramref name="until" />, on tasks not deleted.</summary>
    public static IQueryable<RoundAsk> AskedIn(this IQueryable<RoundAsk> asks, DateTimeOffset from, DateTimeOffset until) =>
        asks.Where(ask => !ask.IsFromImport && ask.Task.DeletedAt == null && ask.AskedAt >= from && ask.AskedAt < until);
}
