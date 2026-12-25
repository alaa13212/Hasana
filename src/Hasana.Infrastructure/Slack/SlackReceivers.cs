using Hasana.Domain.Inbox;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Slack;

/// <summary>The Slack links messages go through now.</summary>
internal sealed class SlackReceivers(HasanaDbContext db) : INoticeReceivers
{
    public NoticeChannel Channel => NoticeChannel.Slack;

    public async Task<ILookup<long, long>> FindAsync(long[] personIds, CancellationToken cancellationToken) =>
        (await db.OpenSlackLinks().Where(link => personIds.Contains(link.PersonId)).Select(link => new { link.PersonId, link.Id }).ToListAsync(cancellationToken)).ToLookup(link => link.PersonId, link => link.Id);
}
