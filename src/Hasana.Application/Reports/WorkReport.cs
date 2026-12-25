namespace Hasana.Application.Reports;

/// <summary>
///     A Report: how long the tasks it covers took and what became of the reviews and decisions asked, beside the period before. In a person's own these are
///     the tasks they had at completion and each asking of them; elsewhere a review or decision counts once however many people it passed through.
/// </summary>
public sealed record WorkReport(ReportDates Dates, CycleFigures Tasks, CycleFigures TasksBefore, ReviewFigures Reviews, ReviewFigures ReviewsBefore)
{
    /// <summary>How many tasks completed in the period are left out: those Hasana did not see given to a person first.</summary>
    public int LeftOut { get; init; }

    /// <summary>The weeks or months of the period, first to last.</summary>
    public IReadOnlyList<ReportPoint> Points { get; init; } = [];

    /// <summary>The figures by the grouping picked; null when there are none.</summary>
    public ReportBreakdown? Breakdown { get; init; }

    /// <summary>The reviews and decisions asked on the work it covers, by reviewer; null in a person's own.</summary>
    public ReviewerTable? Awaited { get; init; }

    /// <summary>The reviews and decisions asked of a team's people and of the team itself, on any work, by reviewer; null but in a team's.</summary>
    public ReviewerTable? Given { get; init; }

    /// <summary>Whether either period holds a completed task or a wait in Intake.</summary>
    public bool HasTasks => Tasks.Completed + TasksBefore.Completed > 0 || (Tasks.TypicalIntakeWait ?? TasksBefore.TypicalIntakeWait) is not null;

    /// <summary>Whether either period holds a review or decision asked.</summary>
    public bool HasReviews => Reviews.Asked + ReviewsBefore.Asked > 0;

    /// <summary>The Report of the figures <paramref name="readout" /> holds.</summary>
    public static WorkReport From(WorkReportReadout readout) => new(readout.Dates, readout.Tasks, readout.TasksBefore, readout.Reviews, readout.ReviewsBefore)
    {
        LeftOut = readout.LeftOut,
        Points = readout.Points,
        Breakdown = readout.Breakdown,
        Awaited = readout.Awaited,
        Given = readout.Given,
    };
}

/// <summary>The figures of a Report, those of the period before, and its tables, null for one it does not have.</summary>
public sealed record WorkReportReadout(ReportDates Dates, CycleFigures Tasks, CycleFigures TasksBefore, ReviewFigures Reviews, ReviewFigures ReviewsBefore)
{
    public required int LeftOut { get; init; }

    public required IReadOnlyList<ReportPoint> Points { get; init; }

    public required ReportBreakdown? Breakdown { get; init; }

    public required ReviewerTable? Awaited { get; init; }

    public required ReviewerTable? Given { get; init; }
}
