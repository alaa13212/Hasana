namespace Hasana.Application.Reports;

/// <summary>The figures of one week or month of a Report's charts.</summary>
public sealed record ReportPoint(ReportDates Dates, CycleFigures Tasks, ReviewFigures Reviews);
