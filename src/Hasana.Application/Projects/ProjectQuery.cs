using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What opening a project's List or Board view asks: the project and the completion filter, or null for the project's default.</summary>
public sealed class ProjectQuery
{
    public long ProjectId { get; set; }

    public TaskFilter? Filter { get; set; }

    /// <summary>The days back from now that count as recently completed; null for the Backlog completion window. At least 1.</summary>
    [PositiveNumber(Refusal.InvalidCompletionWindow)]
    public int? WindowDays { get; set; }

    /// <summary>The date completed work counts from, which wins over <see cref="WindowDays" />; null for none.</summary>
    public DateOnly? Since { get; set; }

    /// <summary>The earliest Original due date to include; null for no lower bound.</summary>
    public DateOnly? OriginalDueFrom { get; set; }

    /// <summary>The latest Original due date to include; null for no upper bound.</summary>
    public DateOnly? OriginalDueTo { get; set; }

    /// <summary>The smallest manual Due date push count to include; null for any count.</summary>
    public int? MinManualPushCount { get; set; }

    /// <summary>The filter builder's conditions, on top of the completion filter; null for none.</summary>
    public FilterGroup? Where { get; set; }

    /// <summary>How to order tasks in each section.</summary>
    public TaskSort Sort { get; set; }

    /// <summary>Whether to reverse the chosen sort order.</summary>
    public bool IsSortDescending { get; set; }
}
