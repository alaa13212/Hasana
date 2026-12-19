using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Repeats;

/// <summary>The task to copy with its subtasks, how many days later the copy's dates fall and when it is made.</summary>
internal readonly record struct CopyPlan(TaskItem Task, int Days, DateTimeOffset Now);
