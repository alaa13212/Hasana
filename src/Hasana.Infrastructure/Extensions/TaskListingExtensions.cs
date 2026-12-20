using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class TaskListingExtensions
{
    /// <summary>
    ///     Every task with each project that lists it or a task above it. Take it into a local variable before using it inside another
    ///     query, which cannot translate the call.
    /// </summary>
    public static IQueryable<TaskListing> TaskListings(this HasanaDbContext db) =>
        db.TaskHomes.Select(home => new TaskListing { TaskId = home.TaskId, ProjectId = home.ProjectId })
            .Concat(db.TaskHomes.SelectMany(home => db.TaskAncestors.Where(above => above.AncestorId == home.TaskId),
                (home, above) => new TaskListing { TaskId = above.TaskId, ProjectId = home.ProjectId }));
}
