using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.DailyRoutines;

/// <summary>The reminders of the Daily routine, one a day at most for each Push device and Slack link of a person.</summary>
internal interface IDailyRoutineReminders
{
    /// <summary>Hands today's reminders to the Notice channels when they are due, for everyone with a step left, and settles that no more go out today but to those for whom that failed, who are tried again.</summary>
    Task QueueDueAsync(CancellationToken cancellationToken);

    /// <summary>The message of <paramref name="delivery" /> as things stand now; null when the person has nothing left, the deadline has passed or the organisation has no reminder any more.</summary>
    Task<NoticeMessage?> FindMessageAsync(NoticeDelivery delivery, CancellationToken cancellationToken);
}
