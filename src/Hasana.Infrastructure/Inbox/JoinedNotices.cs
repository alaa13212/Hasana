namespace Hasana.Infrastructure.Inbox;

/// <summary>Notices waiting in a Notice channel that go as one <paramref name="Message" />, by their ids there, and those with nothing left to tell, which are dropped with them; null when none is left to send.</summary>
internal sealed record JoinedNotices(IReadOnlyList<long> MemberIds, IReadOnlyList<long> DroppedIds, NoticeMessage? Message)
{
    /// <summary>Until when the message waits for others to join; null for one that waits for none.</summary>
    public DateTimeOffset? WaitsUntil { get; init; }
}
