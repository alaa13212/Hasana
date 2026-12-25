using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Where the new tasks of a team go.</summary>
/// <param name="TeamId">The team that owns the tasks' project.</param>
/// <param name="FindAsync">Finds where a task for an assignee goes; null for one that stays with nobody.</param>
internal readonly record struct AssigneePlaces<TAssignee>(long TeamId, Func<TAssignee, Task<AssignmentPlacement?>> FindAsync);
