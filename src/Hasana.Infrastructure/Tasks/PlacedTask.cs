using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A task and where it goes.</summary>
internal readonly record struct PlacedTask(TaskItem Task, AssignmentPlacement Placement);
