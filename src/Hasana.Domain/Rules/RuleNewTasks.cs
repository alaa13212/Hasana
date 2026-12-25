namespace Hasana.Domain.Rules;

/// <summary>The tasks an action of a <see cref="Rule" /> makes, the same as others when they hold the same tasks in the same order.</summary>
public sealed record RuleNewTasks(IReadOnlyList<RuleNewTask> Tasks)
{
    /// <summary>The most tasks one action makes.</summary>
    public const int MAX_COUNT = 20;

    /// <summary>Whether there is a task, there are not too many and each is complete.</summary>
    public bool IsComplete => Tasks.Count is > 0 and <= MAX_COUNT && Tasks.All(task => task.IsComplete);

    public bool Equals(RuleNewTasks? other) => other is not null && Tasks.SequenceEqual(other.Tasks);

    public override int GetHashCode()
    {
        HashCode hash = new();
        foreach (RuleNewTask task in Tasks)
            hash.Add(task);

        return hash.ToHashCode();
    }

    /// <summary>The <paramref name="tasks" />; null for none.</summary>
    public static RuleNewTasks? Of(IEnumerable<RuleNewTask> tasks) => tasks.ToArray() is { Length: > 0 } made ? new RuleNewTasks(made) : null;
}
