using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;
using Hasana.Domain.Views;

namespace Hasana.Application.Projects;

/// <summary>What opening a project's List, Board, Timeline or Calendar view asks: the project and the completion filter, or null for the default of the project's kind in <see cref="Layout" />.</summary>
public sealed class ProjectQuery
{
    public long ProjectId { get; set; }

    /// <summary>Whether to read only what the page header shows, leaving the tasks out: the Overview lists none.</summary>
    public bool IsHeaderOnly { get; set; }

    /// <summary>The layout the tasks are read for.</summary>
    public ViewLayout Layout { get; set; }

    /// <summary>Whether to read what the caller may do to the dates of the project's open tasks shown, as the Timeline and the Calendar view do.</summary>
    public bool ShouldReadDateRights { get; set; }

    /// <summary>Whether to also read what the tasks wait on.</summary>
    public bool ShouldReadDependencies { get; set; }

    /// <summary>Whether to also read which of the tasks shown have subtasks to expand and the subtasks of those expanded.</summary>
    public bool ShouldReadSubtasks { get; set; }

    /// <summary>Whether to also read the names of the tasks that those the project lists are subtasks of.</summary>
    public bool ShouldReadParentNames { get; set; }

    /// <summary>The ids of the tasks whose subtasks the caller expanded on their own screen; left aside for a caller who expands them for everyone.</summary>
    public List<long> ExpandedTaskIds { get; set; } = [];

    /// <summary>The ids of the tasks whose subtasks the caller folded on their own screen; left aside for a caller who folds them for everyone.</summary>
    public List<long> FoldedTaskIds { get; set; } = [];

    /// <summary>The ids of the project's Custom fields whose values to read beside the tasks of a List or Board; one the project does not list is left aside.</summary>
    public List<long> FieldIds { get; set; } = [];

    /// <summary>The id of the project's Dropdown, Date or Duration field that a List or Board groups the tasks by, whose values and options to read; one the project does not list, or of another kind, is left aside.</summary>
    public long? GroupFieldId { get; set; }

    public TaskFilter? Filter { get; set; }

    /// <summary>The days back from now that count as recently completed; null for the Backlog completion window. At least 1.</summary>
    [PositiveNumber(Refusal.InvalidCompletionWindow)]
    public int? WindowDays { get; set; }

    /// <summary>The date completed work counts from, which wins over <see cref="WindowDays" />; null for none.</summary>
    public DateOnly? Since { get; set; }

    /// <summary>The filter builder's conditions, on top of the completion filter, which gives way where <see cref="AskedCompletion" /> says; null for none.</summary>
    public FilterGroup? Where { get; set; }

    /// <summary>How to order tasks in each section.</summary>
    public TaskSort Sort { get; set; }

    /// <summary>Whether to reverse the chosen sort order.</summary>
    public bool IsSortDescending { get; set; }

    /// <summary>The id of the project's Custom field to order by for <see cref="TaskSort.Field" />; one the project does not list leaves the tasks in the section order.</summary>
    public long? SortFieldId { get; set; }
}
