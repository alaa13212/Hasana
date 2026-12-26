using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task and where it goes.</summary>
internal readonly record struct PlacedTask(TaskItem Task, AssignmentPlacement Placement)
{
    /// <summary>The id of the Public form the task came through as an Outside request; null for any other task.</summary>
    public long? OutsideFormId { get; init; }
}
