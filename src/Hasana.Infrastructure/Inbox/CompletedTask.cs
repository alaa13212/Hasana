using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A task that was completed, what the Expected deliverables that were missing then go by, and who is told besides its Requester.</summary>
internal readonly record struct CompletedTask(TaskItem Task, IReadOnlyList<ExpectedDeliverableName> Missing, IReadOnlySet<long> AskingIds);
