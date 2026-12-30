using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Inbox;

/// <summary>A notice on its way to one Push device or Slack link, alone or in one message with others about its task, of its Inbox group or of the change that moved its Due date, or the reminder of a person's Daily routine, which is no notice; gone once it is sent or dropped.</summary>
[Index(nameof(DueAt))]
[Index(nameof(Channel), nameof(ReceiverId))]
public sealed class NoticeDelivery
{
    /// <summary>How long a delivery the other end has trouble with is tried again.</summary>
    public static readonly TimeSpan RETRY_LIMIT = TimeSpan.FromHours(1);

    private static readonly TimeSpan LONGEST_PAUSE = TimeSpan.FromMinutes(15);

    public long Id { get; set; }

    /// <summary>The person it is for.</summary>
    public long RecipientId { get; set; }

    /// <summary>The id of the notice's Inbox item; null for the reminder of the Daily routine.</summary>
    public long? InboxItemId { get; set; }

    public NoticeChannel Channel { get; set; }

    /// <summary>The id of the Push device or Slack link, which may be removed while the delivery waits.</summary>
    public long ReceiverId { get; set; }

    /// <summary>When it was handed to the channel.</summary>
    public DateTimeOffset QueuedAt { get; set; }

    /// <summary>When the delivery is next tried.</summary>
    public DateTimeOffset DueAt { get; set; }

    /// <summary>Until when a process that is sending the delivery keeps it from others; null while none is.</summary>
    public DateTimeOffset? TakenUntil { get; set; }

    /// <summary>Whether it also waits for the Reminder hour of the day its item was made.</summary>
    public bool ShouldWaitForReminderHour { get; set; }

    /// <summary>How many times the other end had trouble with the delivery.</summary>
    public int Failures { get; set; }

    /// <summary>When the other end first had trouble with the delivery; null until it does.</summary>
    public DateTimeOffset? FailingSince { get; set; }

    public Person Recipient { get; set; } = null!;

    [DeleteBehavior(DeleteBehavior.Cascade)]
    public InboxItem? InboxItem { get; set; }

    /// <summary>Notes trouble at the other end at <paramref name="now" />, which asked for a pause of <paramref name="asked" /> if any; false when no try is left within <see cref="RETRY_LIMIT" />.</summary>
    public bool TryPostpone(DateTimeOffset now, TimeSpan? asked)
    {
        TimeSpan pause = TimeSpan.FromMinutes(Math.Min(1 << Failures, LONGEST_PAUSE.TotalMinutes));
        if (asked > pause)
            pause = asked.Value;

        FailingSince ??= now;
        Failures++;
        DueAt = now + pause;
        return DueAt - FailingSince <= RETRY_LIMIT;
    }
}
