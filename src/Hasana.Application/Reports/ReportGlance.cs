namespace Hasana.Application.Reports;

/// <summary>The main figures of a Report over the last four weeks, beside those of the four before, as the same Report opened on that period has them.</summary>
public sealed record ReportGlance(ReportDates Dates, CycleFigures Tasks, CycleFigures TasksBefore, ReviewFigures Reviews, ReviewFigures ReviewsBefore)
{
    /// <summary>How many days one of <see cref="CompletedByWeek" /> covers.</summary>
    public const int DAYS_IN_WEEK = 7;

    /// <summary>How many of the tasks were completed in each seven days of the period, first to last.</summary>
    public required IReadOnlyList<int> CompletedByWeek { get; init; }

    /// <summary>Whether either period holds a completed task or a review or decision asked.</summary>
    public bool HasAny => Tasks.Completed + TasksBefore.Completed + Reviews.Asked + ReviewsBefore.Asked > 0;
}
