using Hasana.Domain.Search;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Search;

/// <summary>Folds the text of every searchable row a save adds or changes into its search text, in the same save.</summary>
internal sealed class SearchTextInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Fold(eventData.Context!, CancellationToken.None);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Fold(eventData.Context!, cancellationToken);
        return ValueTask.FromResult(result);
    }

    private static void Fold(DbContext db, CancellationToken cancellationToken)
    {
        db.ChangeTracker.DetectChanges();
        MarkdownText? markdown = null;
        foreach (EntityEntry entry in db.ChangeTracker.TrackedEntries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified) || entry.Entity is not ISearchable searchable)
                continue;

            if (entry.State == EntityState.Modified && !HasModifiedStringProperty(entry))
                continue;

            markdown ??= new MarkdownText { Stop = cancellationToken };
            searchable.UpdateSearchText(markdown);
            if (entry.State == EntityState.Modified)
                entry.DetectChanges();
        }
    }

    private static bool HasModifiedStringProperty(EntityEntry entry)
    {
        foreach (PropertyEntry property in entry.Properties)
        {
            if (property.IsModified && property.Metadata.ClrType == typeof(string))
                return true;
        }

        return false;
    }
}
