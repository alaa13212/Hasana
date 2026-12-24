using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class OfferedTagExtensions
{
    /// <summary>
    ///     Each of <paramref name="tasks" /> with the tags that a project listing it or a task above it lists, when <paramref name="scope" /> may read that project:
    ///     those the reader sees on the task and may put there.
    /// </summary>
    public static IQueryable<TaggedTask> OfferedTags(this HasanaDbContext db, ReadScope scope, IQueryable<TaskItem> tasks)
    {
        IQueryable<TaskListing> listings = db.TaskListings(tasks);
        return (from listing in listings
                join project in db.Projects.Where(scope.Projects) on listing.ProjectId equals project.Id
                join listed in db.ProjectTags on project.Id equals listed.ProjectId
                select new TaggedTask { TaskId = listing.TaskId, TagId = listed.TagId }).Distinct();
    }
}
