namespace Hasana.Application.Tasks;

/// <summary>Why a shift left a dependent task in conflict with its dates as they were.</summary>
public enum ShiftKeptReason
{
    /// <summary>The task is closed.</summary>
    Closed,

    /// <summary>The task is in a Due date pause.</summary>
    Paused,

    /// <summary>The mover may not change the task's Due date.</summary>
    NoRight,

    /// <summary>The task's owning project has the Shift mode None.</summary>
    ShiftModeNone,
}
