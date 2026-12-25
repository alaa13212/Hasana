using Hasana.Application.Reports;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Reports;

/// <summary>Reads who the reviews and decisions of a Report were asked of, naming only those whose figures the caller may see.</summary>
internal interface IReportAskReader
{
    /// <summary>Each of <paramref name="asks" />.</summary>
    Task<IReadOnlyList<ReviewerAsk>> ReadAsync(IQueryable<RoundAsk> asks, CancellationToken cancellationToken);

    /// <summary>Each ask that the reviews and decisions whose first asks are among <paramref name="firstAsks" /> passed through.</summary>
    Task<IReadOnlyList<ReviewerAsk>> ReadPassedAsync(IQueryable<RoundAsk> firstAsks, CancellationToken cancellationToken);

    /// <summary>
    ///     The asks of <paramref name="window" /> made of the people of the teams with <paramref name="teamIds" />, of those who left them or became their Guests
    ///     until they did, and of the teams themselves.
    /// </summary>
    Task<IReadOnlyList<ReviewerAsk>> ReadGivenAsync(IReadOnlyCollection<long> teamIds, ReportWindow window, CancellationToken cancellationToken);
}
