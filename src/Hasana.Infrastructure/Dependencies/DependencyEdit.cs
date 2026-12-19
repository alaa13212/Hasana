using Hasana.Domain.Activity;

namespace Hasana.Infrastructure.Dependencies;

/// <summary>What was done to a dependency, which its two tasks' Activity history tells in their own words.</summary>
internal enum DependencyEdit
{
    Added,
    TypeChanged,
    Removed,
}

/// <summary>The Activity history kinds that tell a <see cref="DependencyEdit" />.</summary>
internal readonly record struct DependencyKinds(ActivityKind OnBlockedTask, ActivityKind OnBlockingTask)
{
    /// <summary>The kinds that tell <paramref name="edit" />, on the blocked task and on the blocking task.</summary>
    public static DependencyKinds Of(DependencyEdit edit) => edit switch
    {
        DependencyEdit.Added => new DependencyKinds(ActivityKind.BlockingTaskAdded, ActivityKind.BlockedTaskAdded),
        DependencyEdit.TypeChanged => new DependencyKinds(ActivityKind.BlockingTaskTypeChanged, ActivityKind.BlockedTaskTypeChanged),
        DependencyEdit.Removed => new DependencyKinds(ActivityKind.BlockingTaskRemoved, ActivityKind.BlockedTaskRemoved),
        _ => throw new ArgumentOutOfRangeException(nameof(edit), edit, null),
    };
}
