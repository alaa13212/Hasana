using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>A transition of <paramref name="Task" /> with the record that lets it be undone; null for one that cannot be.</summary>
internal readonly record struct TracedTransition(TaskItem Task, ReviewTransition Transition, StatusChange? Record);
