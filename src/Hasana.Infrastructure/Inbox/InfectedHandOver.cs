using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Inbox;

/// <summary>A file with malware that was handed over on a task, and what the Expected deliverables that are missing again without it go by.</summary>
internal readonly record struct InfectedHandOver(TaskItem Task, Attachment File, IReadOnlyList<ExpectedDeliverableName> Missing);
