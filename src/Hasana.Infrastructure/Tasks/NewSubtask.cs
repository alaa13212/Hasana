using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A subtask to add: the task it goes under, whose <see cref="TaskItem.Ancestors" /> are loaded, its name and its place among the subtasks of its section there.</summary>
internal readonly record struct NewSubtask(TaskItem Parent, string Name, int Position)
{
    /// <summary>The parent's section it goes in; null for none.</summary>
    public long? SectionId { get; init; }
}
