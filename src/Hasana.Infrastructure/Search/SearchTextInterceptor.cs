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
        MarkdownText markdown = new() { Stop = cancellationToken };
        db.ChangeTracker.DetectChanges();
        bool hasSearchable = false;
        foreach (EntityEntry entry in db.ChangeTracker.TrackedEntries().Where(entry => entry.State is EntityState.Added or EntityState.Modified).ToList())
        {
            if (entry.Entity is ISearchable searchable)
            {
                searchable.UpdateSearchText(markdown);
                hasSearchable = true;
            }
        }

        if (hasSearchable)
            db.ChangeTracker.DetectChanges();
    }
}
