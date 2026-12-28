using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class AttachmentIdExtensions
{
    /// <summary>The next <paramref name="count" /> ids of attachments, which no other attachment gets.</summary>
    public static async Task<Queue<long>> TakeAttachmentIdsAsync(this HasanaDbContext db, int count, CancellationToken cancellationToken) => count == 0
        ? new Queue<long>()
        : new Queue<long>(await db.Database.SqlQuery<long>($"""SELECT nextval('attachments_id_seq') AS "Value" FROM generate_series(1, {count})""").ToListAsync(cancellationToken));
}
