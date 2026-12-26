using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Apis.Tests;

/// <summary>Also hands every notice to the channel that <paramref name="channel" /> finds for the calling test.</summary>
internal sealed class WorldNotices(Func<RecordingNoticeChannel> channel) : INoticeChannel
{
    public Task DeliverAsync(IReadOnlyList<DeliveredNotice> notices, CancellationToken cancellationToken) => channel().DeliverAsync(notices, cancellationToken);

    public Task KeepBehindAsync(IReadOnlyList<InboxItem> behind, CancellationToken cancellationToken) => channel().KeepBehindAsync(behind, cancellationToken);
}
