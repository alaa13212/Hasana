using Hasana.Domain.Inbox;

namespace Hasana.Infrastructure.Inbox;

/// <summary>The notices of one person that wait in a Notice channel beside <paramref name="Picked" />, whose message is looked for, itself included, and the topics the person chose to get through that channel.</summary>
internal sealed record WaitingNotices(WaitingNotice Picked, IReadOnlyList<WaitingNotice> Notices, IReadOnlySet<NoticeTopic> Topics);
