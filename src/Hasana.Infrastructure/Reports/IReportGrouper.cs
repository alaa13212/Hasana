using Hasana.Application.Reports;

namespace Hasana.Infrastructure.Reports;

/// <summary>Divides what a Report counts into the rows of its table, naming only what the caller may read.</summary>
internal interface IReportGrouper
{
    /// <summary>The groupings that fit <paramref name="work" />, the one it starts with first and the dropdown Custom fields of the projects the caller may read last, by name.</summary>
    Task<IReadOnlyList<ReportGroupBy>> OfferAsync(GroupedWork work, CancellationToken cancellationToken);

    /// <summary>The rows of <paramref name="work" /> by <paramref name="by" />, with no order.</summary>
    Task<IReadOnlyList<ReportGroup>> GroupAsync(GroupedWork work, ReportGroupBy by, CancellationToken cancellationToken);
}
