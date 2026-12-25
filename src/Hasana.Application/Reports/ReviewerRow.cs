namespace Hasana.Application.Reports;

/// <summary>What became of the reviews and decisions one reviewer was asked for, each asking counted.</summary>
public sealed record ReviewerRow(Reviewer Reviewer, ReviewFigures Figures)
{
    /// <summary>A row for each reviewer among <paramref name="asks" />, with those waiting counted at <paramref name="moment" />.</summary>
    public static IReadOnlyList<ReviewerRow> ListOf(IEnumerable<ReviewerAsk> asks, ReportMoment moment) => asks
        .GroupBy(ask => ask.Reviewer, ask => ask.Times)
        .Select(reviewer => new ReviewerRow(reviewer.Key, ReviewFigures.From(reviewer.ToList(), moment)))
        .OrderBy(row => row.Reviewer.Kind)
        .ToList();
}
