using Hasana.Application.Refusals;

namespace Hasana.Application.Selections;

/// <summary>A change refused by some task of a Selection, which left every task as it was.</summary>
public sealed class SelectionRefusedException(IReadOnlyList<BlockingTask> tasks) : RefusedException(Refusal.SelectionRefused)
{
    /// <summary>The tasks in the way, at least one, each with its reason.</summary>
    public IReadOnlyList<BlockingTask> Tasks { get; } = tasks;
}
