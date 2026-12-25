using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The notices of one person that wait in a Notice channel beside the one with <paramref name="PickedId" />, itself included, and the topics the person chose to get through that channel.</summary>
internal sealed record WaitingNotices(long PickedId, IReadOnlyList<WaitingNotice> Notices, IReadOnlySet<NoticeTopic> Topics)
{
    /// <summary>The notice whose message is looked for.</summary>
    public WaitingNotice Picked { get; } = Notices.Single(notice => notice.Id == PickedId);
}
