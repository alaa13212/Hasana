using Hasana.Application.People;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>An Inbox item as its queue lists it, worded in the recipient's language, with <c>ProjectId</c> the project whose page shows the task to them, or null when no readable project page does, and <c>SnoozedUntil</c> when a snoozed item comes back.</summary>
public sealed record InboxItemView(long Id, NoticeKind Kind, PersonSummary Actor, long TaskId, long? ProjectId, string Text, DateTimeOffset At, bool IsNew, DateTimeOffset? SnoozedUntil = null);
