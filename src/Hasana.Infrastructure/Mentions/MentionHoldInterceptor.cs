using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Mentions;

/// <summary>Holds the people whom any text a save writes mentions, as <see cref="DbContextExtensions.HoldNamedPeopleAsync" /> does, until the transaction the save is in ends.</summary>
internal sealed class MentionHoldInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        DbContext db = eventData.Context!;
        await db.HoldNamedPeopleAsync(db.ChangeTracker.TrackedEntries().WrittenTexts().SelectMany(text => text.MentionedPersonIds()).Distinct().ToArray(), cancellationToken);
        return result;
    }
}
