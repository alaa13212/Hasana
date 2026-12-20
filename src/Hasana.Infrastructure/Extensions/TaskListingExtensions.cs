using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class TaskListingExtensions
{
    /// <summary>
    ///     Every task with each project that lists it or a task above it. Take it into a local variable before using it inside another
    ///     query, which cannot translate the call.
    /// </summary>
    public static IQueryable<TaskListing> TaskListings(this HasanaDbContext db) =>
        db.TaskHomes.AsListings().Concat(db.ListingsFromAbove(db.TaskAncestors));

    /// <summary>The same for the tasks of <paramref name="tasks" /> only.</summary>
    public static IQueryable<TaskListing> TaskListings(this HasanaDbContext db, IQueryable<TaskItem> tasks) =>
        db.TaskHomes.Where(home => tasks.Any(task => task.Id == home.TaskId)).AsListings()
            .Concat(db.ListingsFromAbove(db.TaskAncestors.Where(above => tasks.Any(task => task.Id == above.TaskId))));

    private static IQueryable<TaskListing> AsListings(this IQueryable<TaskHome> homes) =>
        homes.Select(home => new TaskListing { TaskId = home.TaskId, ProjectId = home.ProjectId });

    private static IQueryable<TaskListing> ListingsFromAbove(this HasanaDbContext db, IQueryable<TaskAncestor> ancestors) =>
        db.TaskHomes.SelectMany(home => ancestors.Where(above => above.AncestorId == home.TaskId),
            (home, above) => new TaskListing { TaskId = above.TaskId, ProjectId = home.ProjectId });
}
