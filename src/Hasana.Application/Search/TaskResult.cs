using Hasana.Application.Reports;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Search;

/// <summary>A task a search found; <c>ProjectId</c> and <c>ProjectName</c> name the project whose page shows it to the searcher, or are null when no readable project page does.</summary>
public sealed record TaskResult(long Id, string Name, WorkStatus Status, long? ProjectId, string? ProjectName, string? StatusName = null)
{
    /// <summary>The task as every task list shows it; null where the search did not read it.</summary>
    public TaskRow? Row { get; init; }

    /// <summary>Whether the searcher may change the task, and so complete it.</summary>
    public bool CanChange { get; init; }

    /// <summary>Where the task has a word of the search that its name lacks; null when the name has them all.</summary>
    public SearchExcerpt? Excerpt { get; init; }

    /// <summary>What a number of a Report counted the task for; null for a search from no Report.</summary>
    public ReportedTask? Reported { get; init; }

    /// <summary>The result for <paramref name="task" /> with what <paramref name="readout" /> read beside it.</summary>
    public static TaskResult From(TaskItem task, TaskResultReadout readout) =>
        new(task.Id, task.Name, task.Status, readout.Page?.Id, readout.Page?.Name, task.PendingTypeName)
        {
            Row = readout.Row,
            CanChange = readout.CanChange,
            Reported = readout.Reported,
            Excerpt = readout.Excerpt,
        };

    /// <summary>The result with what <paramref name="change" /> makes of its task.</summary>
    public TaskResult Changing(Func<TaskRow, TaskRow> change)
    {
        TaskRow changed = change(Row ?? TaskRow.Of(this));
        return this with { Name = changed.Name, Status = changed.Status, StatusName = changed.StatusName, Row = Row is null ? null : changed };
    }
}

/// <summary>What a search reads beside a task it found: the project whose page shows it to the searcher, or null when no readable project page does, its row, whether the searcher may change it, what a number of a Report counted it for, or null for a search from no Report, and where it has a word its name lacks, or null for nowhere.</summary>
public readonly record struct TaskResultReadout(Project? Page, TaskRow? Row, bool CanChange, ReportedTask? Reported, SearchExcerpt? Excerpt);
