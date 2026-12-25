namespace Hasana.Infrastructure.Reports;

/// <summary>What a Report covers and what of it one period counts.</summary>
internal readonly record struct GroupedWork(ReportedWork Work, CountedWork Counted);
