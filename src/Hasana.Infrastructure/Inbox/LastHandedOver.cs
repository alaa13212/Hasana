using Hasana.Domain.People;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The last missing Expected deliverable of a task, handed over: who is told, and who handed it over.</summary>
internal readonly record struct LastHandedOver(TaskItem Task, IReadOnlySet<long> ToldIds, Maker By);
