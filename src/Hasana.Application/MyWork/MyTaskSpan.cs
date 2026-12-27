namespace Hasana.Application.MyWork;

/// <summary>When the tasks of a group of My Tasks are due, while the person keeps no sections of their own.</summary>
public enum MyTaskSpan
{
    /// <summary>Today or before.</summary>
    Today,

    /// <summary>After today, by the last day of the current week.</summary>
    ThisWeek,

    /// <summary>After the current week.</summary>
    Later,

    NoDueDate,

    /// <summary>No matter when: the tasks that are not the person's move, which stay in their folds.</summary>
    Folded,
}
