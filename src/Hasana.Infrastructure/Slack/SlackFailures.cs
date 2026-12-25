using Hasana.Domain.Inbox;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Slack;

internal sealed class SlackFailures(HasanaDbContext db, INoticeProducer notices) : ISlackFailures
{
    public Task StopAsync(SlackConnection connection, SlackProblem problem, CancellationToken cancellationToken) => db.ChangeHoldingSlackAsync(async () =>
    {
        SlackConnection? current = await db.SlackConnections.SingleOrDefaultAsync(cancellationToken);
        if (current is not { Problem: null } || current.EncryptedToken != connection.EncryptedToken)
            return;

        current.Problem = problem;
        await db.SaveChangesAsync(cancellationToken);
        await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Slack, cancellationToken);
        await notices.ProduceSlackRefusedAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    });

    public Task RefuseLinkAsync(long linkId, CancellationToken cancellationToken) => db.ChangeHoldingSlackAsync(async () =>
    {
        if (await db.SlackLinks.SingleOrDefaultAsync(made => made.Id == linkId, cancellationToken) is not { IsRefused: false } link)
            return;

        link.IsRefused = true;
        await db.SaveChangesAsync(cancellationToken);
        await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Slack && delivery.ReceiverId == linkId, cancellationToken);
        await notices.ProduceSlackLinkRefusedAsync(link.PersonId, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    });
}
