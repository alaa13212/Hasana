using Hasana.Domain.Search;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Search;

/// <summary>Folds the text of every searchable row a save adds or changes into its search text, in the same save.</summary>
internal sealed class SearchTextInterceptor : SaveChangesInterceptor
{
    private static readonly MarkdownText MARKDOWN = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Fold(eventData.Context!);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Fold(eventData.Context!);
        return ValueTask.FromResult(result);
    }

    private static void Fold(DbContext db)
    {
        db.ChangeTracker.DetectChanges();
        foreach (EntityEntry entry in db.ChangeTracker.Entries().Where(entry => entry.State is EntityState.Added or EntityState.Modified).ToList())
        {
            if (entry.Entity is ISearchable searchable)
                searchable.UpdateSearchText(MARKDOWN);
        }

        db.ChangeTracker.DetectChanges();
    }
}
