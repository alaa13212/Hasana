using Hasana.Domain.Inbox;
using Hasana.Domain.Push;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Push;

/// <summary>The Push devices that are not quiet, while push is on for the organisation.</summary>
internal sealed class PushReceivers(HasanaDbContext db, TimeProvider clock) : INoticeReceivers
{
    public NoticeChannel Channel => NoticeChannel.Push;

    public async Task<ILookup<long, long>> FindAsync(long[] personIds, CancellationToken cancellationToken)
    {
        DateTimeOffset quietSince = clock.GetUtcNow() - PushDevice.QUIET_AFTER;
        return (await db.PushDevices
            .Where(device => personIds.Contains(device.PersonId) && device.Address != null && device.LastUsedAt > quietSince && db.Organisations.Any(organisation => organisation.IsPushOn))
            .Select(device => new { device.PersonId, device.Id }).ToListAsync(cancellationToken)).ToLookup(device => device.PersonId, device => device.Id);
    }
}
