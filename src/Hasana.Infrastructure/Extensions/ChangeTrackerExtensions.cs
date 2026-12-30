using Microsoft.EntityFrameworkCore;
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

    /// <summary>The texts that a save writes of the entries it adds or changes.</summary>
    public static IEnumerable<string> WrittenTexts(this IEnumerable<EntityEntry> entries) => entries.Where(entry => entry.State is EntityState.Added or EntityState.Modified)
        .SelectMany(entry => entry.Properties.Where(property => property.Metadata.ClrType == typeof(string) && (entry.State == EntityState.Added || property.IsModified)))
        .Select(property => property.CurrentValue as string).OfType<string>();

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
