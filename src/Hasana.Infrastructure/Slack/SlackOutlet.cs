using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Slack;

/// <summary>Sends to people themselves in the connected Slack workspace, about one message a second to each, through the Slack links it does not refuse, while Slack messages are on for the organisation and its connection has no problem.</summary>
internal sealed class SlackOutlet(HasanaDbContext db, ISlackSender sender, TimeProvider clock) : INoticeOutlet
{
    /// <summary>The time from one message to a person to the next.</summary>
    private static readonly TimeSpan SPACING = TimeSpan.FromSeconds(1);

    public NoticeChannel Channel => NoticeChannel.Slack;

    public int MaxAtOnce => 1;

    public IQueryable<NoticeDelivery> Free(IQueryable<NoticeDelivery> deliveries)
    {
        DateTimeOffset now = clock.GetUtcNow();
        return deliveries.Where(delivery => !db.SlackLinks.Any(link => link.Id == delivery.ReceiverId && link.NextMessageAt > now) && !db.SlackConnections.Any(connection => connection.PausedUntil > now));
    }

    public FormattableString Hold(long receiverId) => $"SELECT 1 FROM slack_links WHERE id = {receiverId} FOR NO KEY UPDATE";

    public async Task<INoticeReceiver?> FindAsync(long receiverId, CancellationToken cancellationToken)
    {
        if (await db.OpenSlackLinks().SingleOrDefaultAsync(made => made.Id == receiverId, cancellationToken) is not { } link
            || await db.SlackConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken) is not { } connection)
            return null;

        return new Receiver(sender, new OpenSlackLink(link, connection), await db.Organisations.Select(organisation => organisation.CanSlackNamePrivateWork).SingleAsync(cancellationToken));
    }

    public async Task NoteSendingAsync(long receiverId, CancellationToken cancellationToken)
    {
        DateTimeOffset next = clock.GetUtcNow() + SPACING;
        await db.SlackLinks.Where(link => link.Id == receiverId).ExecuteUpdateAsync(set => set.SetProperty(link => link.NextMessageAt, next), cancellationToken);
    }

    public Task PauseAsync(long receiverId, DateTimeOffset until, CancellationToken cancellationToken) =>
        db.SlackConnections.Where(connection => connection.PausedUntil == null || connection.PausedUntil < until)
            .ExecuteUpdateAsync(set => set.SetProperty(connection => connection.PausedUntil, until), cancellationToken);

    /// <summary>One person in Slack.</summary>
    private sealed class Receiver(ISlackSender sender, OpenSlackLink link, bool canNamePrivateWork) : INoticeReceiver
    {
        public bool CanNamePrivateWork => canNamePrivateWork;

        public Task<SendingTrouble?> SendAsync(NoticeMessage message, CancellationToken cancellationToken) => sender.SendAsync(link, message, cancellationToken);
    }
}
