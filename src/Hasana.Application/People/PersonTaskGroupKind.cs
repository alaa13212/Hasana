namespace Hasana.Application.People;

/// <summary>When the open tasks of a group on a person's page are due.</summary>
public enum PersonTaskGroupKind
{
    /// <summary>Late: past its Due date, which is not paused.</summary>
    Overdue,

    /// <summary>By the last day of the current week, and not late.</summary>
    ThisWeek,

    /// <summary>After the current week.</summary>
    Later,

    NoDueDate,
}
