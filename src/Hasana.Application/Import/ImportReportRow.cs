using Hasana.Domain.Goals;
using Hasana.Domain.Import;

namespace Hasana.Application.Import;

/// <summary>
///     An entry of the Import report: what happened, the Asana id and the name of the project, portfolio, goal or project template it is about, and the name and the day in Asana of what was lost or changed, null where it
///     has none; for a dropped dependency, the name is the blocked task's and <paramref name="WaitsOn" /> the blocking one's. The id and the name are empty in an entry about the whole load.
/// </summary>
public sealed record ImportReportRow(long Id, ImportReportKind Kind, string SourceGid, string SourceName, string? Subject, DateOnly? Date, string? WaitsOn = null)
{
    /// <summary>Whether the entry is about the whole load instead of one project, portfolio, goal or project template.</summary>
    public bool IsAboutWholeLoad => SourceGid.Length == 0;

    /// <summary>The task the entry is about, or that lost what <c>Subject</c> names; null for an entry about no one task, for a task the load did not make and once the task is gone.</summary>
    public ImportReportTask? Task { get; init; }

    /// <summary>The name of the Task template the entry is about, or that lost what <c>Subject</c> names; null for any other entry.</summary>
    public string? Template { get; init; }

    /// <summary>What there is to tell of an Asana project template; null for any other entry.</summary>
    public ImportReportProjectTemplate? ProjectTemplate { get; init; }

    /// <summary>The number the goal was at in Asana, for one that arrived at another figure; null for nowhere and in any other entry. <c>Subject</c> is the figure as Asana showed it, if it did.</summary>
    public GoalAmount? AsanaFigure { get; init; }

    /// <summary>The number the goal arrived at, for one that arrived at another figure than Asana's; null for nowhere and in any other entry.</summary>
    public GoalAmount? Figure { get; init; }

    /// <summary>The row of <paramref name="entry" />, whose project is loaded, about <paramref name="task" />, null for none.</summary>
    public static ImportReportRow From(ImportReportEntry entry, ImportReportTask? task) => new(entry.Id, entry.Kind, entry.SourceGid, entry.SourceName, entry.Subject, entry.Date, entry.WaitsOn)
    {
        Task = task,
        Template = entry.Template,
        ProjectTemplate = ImportReportProjectTemplate.From(entry),
        AsanaFigure = AmountOf(entry.AsanaFigure),
        Figure = AmountOf(entry.Figure),
    };

    private static GoalAmount? AmountOf(GoalStanding? standing) => standing?.Measure.AmountOf(standing.Current);
}
