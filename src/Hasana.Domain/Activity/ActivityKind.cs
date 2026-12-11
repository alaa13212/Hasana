namespace Hasana.Domain.Activity;

/// <summary>What a task's activity entry records.</summary>
public enum ActivityKind
{
    /// <summary>The task was added.</summary>
    Created,

    /// <summary>The name changed, from and to.</summary>
    Renamed,

    /// <summary>The description changed.</summary>
    DescriptionChanged,

    /// <summary>The status changed, from and to.</summary>
    StatusChanged,

    /// <summary>The task was assigned to the person with the target id.</summary>
    Assigned,

    /// <summary>A subtask was added, with the target id and its name as the to value.</summary>
    SubtaskAdded,

    /// <summary>A subtask was moved to another place among its siblings, with the target id and its name as the to value.</summary>
    SubtaskMoved,
}
