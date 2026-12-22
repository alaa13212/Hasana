using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What opening a project's List, Board or Timeline view asks: the project and the completion filter, or null for the project's default.</summary>
public sealed class ProjectQuery
{
    public long ProjectId { get; set; }

    /// <summary>Whether to read only what the page header shows, leaving the tasks out: the Overview lists none.</summary>
    public bool IsHeaderOnly { get; set; }

    /// <summary>Whether to also find which of the tasks are in conflict with one they wait on, which the List and Board do not show.</summary>
    public bool ShouldFindConflicts { get; set; }

    public TaskFilter? Filter { get; set; }

    /// <summary>The days back from now that count as recently completed; null for the Backlog completion window. At least 1.</summary>
    [PositiveNumber(Refusal.InvalidCompletionWindow)]
    public int? WindowDays { get; set; }

    /// <summary>The date completed work counts from, which wins over <see cref="WindowDays" />; null for none.</summary>
    public DateOnly? Since { get; set; }

    /// <summary>The filter builder's conditions, on top of the completion filter; null for none.</summary>
    public FilterGroup? Where { get; set; }

    /// <summary>How to order tasks in each section.</summary>
    public TaskSort Sort { get; set; }

    /// <summary>Whether to reverse the chosen sort order.</summary>
    public bool IsSortDescending { get; set; }
}
