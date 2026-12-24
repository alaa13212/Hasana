using Hasana.Domain.Tasks;

namespace Hasana.Domain.Rules;

/// <summary>The statuses a <see cref="Rule" /> sets.</summary>
public static class RuleStatuses
{
    /// <summary>Those a Rule may set, in the order a task passes through them.</summary>
    public static IReadOnlyList<WorkStatus> Settable { get; } = [WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.Done];
}
