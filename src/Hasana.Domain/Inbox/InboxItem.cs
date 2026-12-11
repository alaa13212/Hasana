using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Inbox;

/// <summary>A notice in one person's Inbox, new until they see it, and put away by snoozing or archiving it.</summary>
[Index(nameof(RecipientId), nameof(Queue), nameof(CreatedAt))]
public sealed class InboxItem
{
    public long Id { get; set; }

    public long RecipientId { get; set; }

    /// <summary>The queue the item lands in, which follows from its kind.</summary>
    public InboxQueue Queue { get; set; }

    public NoticeKind Kind { get; set; }

    /// <summary>The id of the person whose change produced the notice.</summary>
    public long ActorId { get; set; }

    public long TaskId { get; set; }

    /// <summary>The id of the comment that mentions the recipient or their team; null for a notice no comment produced.</summary>
    public long? CommentId { get; set; }

    /// <summary>The id of the team the comment mentions; null unless the kind is <see cref="NoticeKind.MentionedYourTeam" />.</summary>
    public long? TeamId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the recipient saw the item; null while it is new.</summary>
    public DateTimeOffset? SeenAt { get; set; }

    /// <summary>Until when the item is put away; null for an item that is not snoozed.</summary>
    public DateTimeOffset? SnoozedUntil { get; set; }

    /// <summary>When the recipient archived the item; null while it stands.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }

    public Person Recipient { get; set; } = null!;

    public Person Actor { get; set; } = null!;

    public TaskItem Task { get; set; } = null!;

    public Comment? Comment { get; set; }

    public Team? Team { get; set; }

    /// <summary>Whether the recipient has not yet seen the item.</summary>
    public bool IsNew => SeenAt is null;

    /// <summary>Whether the item is in its queue at <paramref name="now" />: not archived and not snoozed.</summary>
    public bool IsListedAt(DateTimeOffset now) => ArchivedAt is null && (SnoozedUntil is null || SnoozedUntil <= now);

    /// <summary>Notes that the recipient saw the item at <paramref name="now" />.</summary>
    public void MarkSeen(DateTimeOffset now) => SeenAt ??= now;

    /// <summary>Puts the item away until <paramref name="until" />, when it comes back as new.</summary>
    public void Snooze(DateTimeOffset until)
    {
        SnoozedUntil = until;
        SeenAt = null;
    }

    /// <summary>Archives the item at <paramref name="now" />.</summary>
    public void Archive(DateTimeOffset now) => ArchivedAt ??= now;
}
