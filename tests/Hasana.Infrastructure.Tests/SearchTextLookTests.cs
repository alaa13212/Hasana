using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Tests;

/// <summary>What the interceptors that run after the folding of search text see of it.</summary>
public sealed class SearchTextLookTests
{
    [Fact]
    public void The_folded_text_of_a_changed_row_is_seen_as_changed_by_the_next_interceptor()
    {
        NextInterceptor next = new();
        DbContextOptionsBuilder<HasanaDbContext> options = new();
        HasanaDatabase.Configure(options, "Host=localhost").AddInterceptors(next);
        using HasanaDbContext db = new(options.Options);
        Project project = new() { Id = 1, Name = "Spring release" };
        db.Attach(project);
        project.Name = "Autumn release";

        db.SaveChanges();

        Assert.Equal([nameof(Project.Name), nameof(Project.SearchText)], next.Changed.Order());
    }

    /// <summary>Notes which properties of projects it finds changed, and saves nothing.</summary>
    private sealed class NextInterceptor : SaveChangesInterceptor
    {
        public IReadOnlyList<string> Changed { get; private set; } = [];

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            EntityEntry<Project> entry = Assert.Single(eventData.Context!.ChangeTracker.TrackedEntries<Project>());
            Changed = entry.Properties.Where(property => property.IsModified).Select(property => property.Metadata.Name).ToArray();
            return InterceptionResult<int>.SuppressWithResult(0);
        }
    }
}
