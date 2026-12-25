namespace Hasana.Infrastructure.Inbox;

/// <summary>Decides which notices that wait in a Notice channel go as one message, and words it as their recipient may read them now.</summary>
internal interface INoticeJoiner
{
    /// <summary>
    ///     The message that the picked one of <paramref name="notices" /> goes in: with the others of its Inbox group, or of the Due dates one change moved, as their sentence and count,
    ///     else with those about its task, led by what asks most. Each is told as the kind that asks most among those its recipient chose, may still read and that still waits,
    ///     and one that was seen, archived or snoozed, or has no such kind, is dropped.
    /// </summary>
    Task<JoinedNotices> JoinAsync(WaitingNotices notices, CancellationToken cancellationToken);
}
