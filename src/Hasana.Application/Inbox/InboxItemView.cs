using Hasana.Application.People;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>An Inbox item as its queue lists it, worded in the recipient's language, about the task <c>TaskId</c> or, when null, a new agent connection, an ended crawl or, with <c>TeamId</c> the team that was left, a departure, with <c>ProjectId</c> the project whose page shows the task to them, or null when no readable project page does, and <c>SnoozedUntil</c> when a snoozed item comes back.</summary>
public sealed record InboxItemView(long Id, NoticeKind Kind, PersonSummary Actor, long? TaskId, long? ProjectId, string Text, DateTimeOffset At, bool IsNew, DateTimeOffset? SnoozedUntil = null, long? TeamId = null)
{
    /// <summary>The view of <paramref name="item" />, which needs its actor loaded, worded as <paramref name="text" />.</summary>
    public static InboxItemView From(InboxItem item, string text) =>
        new(item.Id, item.Kind, PersonSummary.Of(item.Actor, item.IsByAgent), item.TaskId, item.ProjectId, text, item.CreatedAt, item.IsNew, item.SnoozedUntil, item.TeamId);
}
