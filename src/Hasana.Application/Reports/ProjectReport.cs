namespace Hasana.Application.Reports;

/// <summary>A project's Report: how long the tasks it lists took and what became of the reviews and decisions asked on them, each counted once however many people it passed through, beside the period before.</summary>
public sealed record ProjectReport(ReportDates Dates, CycleFigures Tasks, CycleFigures TasksBefore, ReviewFigures Reviews, ReviewFigures ReviewsBefore)
{
    /// <summary>How many tasks completed in the period are left out: those Hasana did not see given to a person first.</summary>
    public int LeftOut { get; init; }

    /// <summary>The weeks or months of the period, first to last.</summary>
    public IReadOnlyList<ReportPoint> Points { get; init; } = [];
}
