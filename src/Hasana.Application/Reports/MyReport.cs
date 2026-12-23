namespace Hasana.Application.Reports;

/// <summary>A person's own Report: the reviews and decisions asked of them in the period, beside those of the period before.</summary>
public sealed record MyReport(ReportDates Dates, ReviewFigures Reviews, ReviewFigures ReviewsBefore);
