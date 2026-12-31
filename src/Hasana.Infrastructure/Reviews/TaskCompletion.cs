using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>A completed task, and whether it was a Milestone when it was completed.</summary>
internal readonly record struct TaskCompletion(TaskItem Task, bool IsMilestone);
