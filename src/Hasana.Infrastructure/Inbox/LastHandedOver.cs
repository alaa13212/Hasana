using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The last missing Expected deliverable of a task, handed over: who is told, and the id of the person who handed it over, null when nobody did.</summary>
internal readonly record struct LastHandedOver(TaskItem Task, IReadOnlySet<long> ToldIds, long? ById);
