using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads tracked entries without running change detection again.</summary>
internal static class ChangeTrackerExtensions
{
    /// <summary>The tracked entries of <paramref name="tracker" /> as they stand, without running <see cref="ChangeTracker.DetectChanges" />.</summary>
    public static IEnumerable<EntityEntry> TrackedEntries(this ChangeTracker tracker) =>
        WithoutDetecting(tracker, current => current.Entries());

    /// <summary>The tracked entries of <typeparamref name="TEntity" /> in <paramref name="tracker" /> as they stand, without running <see cref="ChangeTracker.DetectChanges" />.</summary>
    public static IEnumerable<EntityEntry<TEntity>> TrackedEntries<TEntity>(this ChangeTracker tracker) where TEntity : class =>
        WithoutDetecting(tracker, current => current.Entries<TEntity>());

    private static TResult WithoutDetecting<TResult>(ChangeTracker tracker, Func<ChangeTracker, TResult> read)
    {
        bool isAutomatic = tracker.AutoDetectChangesEnabled;
        tracker.AutoDetectChangesEnabled = false;
        try
        {
            return read(tracker);
        }
        finally
        {
            tracker.AutoDetectChangesEnabled = isAutomatic;
        }
    }
}
