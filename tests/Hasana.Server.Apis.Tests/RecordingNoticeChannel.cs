using Hasana.Application.Inbox;
using Hasana.Domain.Inbox;

namespace Hasana.Server.Apis.Tests;

/// <summary>A notice channel that keeps what it was asked to deliver, as a Slack or email digest channel would receive it.</summary>
public sealed class RecordingNoticeChannel : INoticeChannel
{
    private readonly List<(Notice Notice, string Recipient)> _delivered = new();

    public IReadOnlyList<(Notice Notice, string Recipient)> Delivered
    {
        get
        {
            lock (_delivered)
                return _delivered.ToList();
        }
    }

    public Task DeliverAsync(IReadOnlyList<DeliveredNotice> notices, CancellationToken cancellationToken)
    {
        lock (_delivered)
            _delivered.AddRange(notices.Select(told => (told.Notice, $"{told.Recipient.Name}:{told.Recipient.Language.Code}")));

        return Task.CompletedTask;
    }

    public Task KeepBehindAsync(IReadOnlyList<InboxItem> behind, CancellationToken cancellationToken) => Task.CompletedTask;
}
