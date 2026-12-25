using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>A new task, whom it is for and the dates it is to have; null for none.</summary>
internal readonly record struct DatedTask<TAssignee>(TaskItem Task, TAssignee Assignee, DateOnly? Start, DateOnly? Due);
