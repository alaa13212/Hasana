using Hasana.Domain.Attachments;
using Hasana.Domain.Drafts;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Records <see cref="Attachment.HasBeenShown" /> for the Text pictures that any text a save writes shows, a draft aside. One whose row another change holds is left to <see cref="LeftTextPictureWorker" />.</summary>
internal sealed class PictureShowingInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        DbContext db = eventData.Context!;
        long[] ids = db.ChangeTracker.TrackedEntries().Where(entry => entry.State is EntityState.Added or EntityState.Modified && entry.Entity is not Draft).SelectMany(WrittenIds).Distinct().ToArray();
        if (ids.Length > 0)
        {
            await db.Database.ExecuteSqlAsync($"""
                UPDATE attachments SET has_been_shown = true
                WHERE id IN (SELECT id FROM attachments WHERE id = ANY({ids}) AND is_text_picture AND NOT has_been_shown FOR NO KEY UPDATE SKIP LOCKED)
                """, cancellationToken);
        }

        return result;
    }

    /// <summary>The ids of the attachments named in the texts of <paramref name="entry" /> that the save writes.</summary>
    private static IEnumerable<long> WrittenIds(EntityEntry entry) => entry.Properties
        .Where(property => property.Metadata.ClrType == typeof(string) && (entry.State == EntityState.Added || property.IsModified))
        .SelectMany(property => (property.CurrentValue as string)?.NamedAttachmentIds() ?? []);
}
