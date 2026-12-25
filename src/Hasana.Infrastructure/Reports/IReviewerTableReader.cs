using Hasana.Application.Reports;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reports;

/// <summary>Reads who the reviews and decisions of a Report were asked of, naming only those whose figures the caller may see.</summary>
internal interface IReviewerTableReader
{
    /// <summary>The rows of the reviews and decisions of <paramref name="window" /> whose first asks are among <paramref name="firstAsks" />, by whoever they were asked of.</summary>
    Task<IReadOnlyList<ReviewerRow>> ReadAwaitedAsync(IQueryable<RoundAsk> firstAsks, ReportWindow window, CancellationToken cancellationToken);

    /// <summary>
    ///     The reviews and decisions of <paramref name="window" /> asked of the people of the teams with <paramref name="teamIds" />, of those who left them or became their Guests
    ///     until they did, and of the teams themselves.
    /// </summary>
    Task<ReviewerTable> ReadGivenAsync(IReadOnlyCollection<long> teamIds, ReportWindow window, CancellationToken cancellationToken);
}
