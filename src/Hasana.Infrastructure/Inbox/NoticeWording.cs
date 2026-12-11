using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What a notice names, to be worded: its kind, who produced it, the task and, for a team mention, the team.</summary>
internal readonly record struct NoticeWording(NoticeKind Kind, string Actor, string Task, string? Team);
