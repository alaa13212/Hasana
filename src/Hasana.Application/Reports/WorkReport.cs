namespace Hasana.Application.Reports;

/// <summary>
///     A Report: how long the tasks it covers took and what became of the reviews and decisions asked, beside the period before. In a person's own these are
///     the tasks they had at completion and each asking of them; elsewhere a review or decision counts once however many people it passed through.
/// </summary>
public sealed record WorkReport(ReportDates Dates, CycleFigures Tasks, CycleFigures TasksBefore, ReviewFigures Reviews, ReviewFigures ReviewsBefore)
{
    /// <summary>The name of the team, project or portfolio; null for a person's own.</summary>
    public string? Name { get; init; }

    /// <summary>How many tasks completed in the period are left out: those Hasana did not see given to a person first.</summary>
    public int LeftOut { get; init; }

    /// <summary>The weeks or months of the period, first to last.</summary>
    public IReadOnlyList<ReportPoint> Points { get; init; } = [];

    /// <summary>Whether either period holds a completed task or a wait in Intake.</summary>
    public bool HasTasks => Tasks.Completed + TasksBefore.Completed > 0 || (Tasks.TypicalIntakeWait ?? TasksBefore.TypicalIntakeWait) is not null;

    /// <summary>Whether either period holds a review or decision asked.</summary>
    public bool HasReviews => Reviews.Asked + ReviewsBefore.Asked > 0;
}
