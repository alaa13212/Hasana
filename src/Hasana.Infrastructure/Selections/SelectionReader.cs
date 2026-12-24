using Hasana.Application.Projects;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Selections;

internal sealed class SelectionReader(HasanaDbContext db, IVisibility visibility, ITaskAccess access, ITaskReviews reviews, IDeletionRights deletionRights) : ISelectionReader
{
    public async Task<SelectedTasks> ReadAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => taskIds.Contains(task.Id));
        Dictionary<long, TaskItem> tasks = await readable.Include(task => task.Project).ToDictionaryAsync(task => task.Id, cancellationToken);
        return new SelectedTasks(taskIds, tasks, await access.FindChangeableAsync(readable, cancellationToken));
    }

    public async Task<SelectedReviews> ReadReviewsAsync(SelectedTasks tasks, CancellationToken cancellationToken) =>
        new(tasks, await reviews.ReadStatesAsync(tasks.Readable.Values.ToList(), cancellationToken));

    public async Task<SelectedTags> ReadTagsAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] ids = tasks.Readable.Keys.ToArray();
        IQueryable<TaskListing> listings = db.TaskListings(db.Tasks.Where(task => ids.Contains(task.Id)));
        List<TaggedTask> offered = await (
                from listing in listings
                join project in db.Projects.Where(scope.Projects) on listing.ProjectId equals project.Id
                join listed in db.ProjectTags on project.Id equals listed.ProjectId
                select new TaggedTask(listing.TaskId, listed.TagId))
            .Distinct().ToListAsync(cancellationToken);
        List<TaggedTask> worn = await db.TaskTags.Where(tag => ids.Contains(tag.TaskId)).Select(tag => new TaggedTask(tag.TaskId, tag.TagId)).ToListAsync(cancellationToken);
        long[] tagIds = offered.Select(tag => tag.TagId).Distinct().ToArray();
        List<TagSummary> listedTags = await db.Tags.Where(tag => tagIds.Contains(tag.Id)).OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id).Select(TagSummary.FROM_TAG).ToListAsync(cancellationToken);
        return new SelectedTags(listedTags, offered.ToHashSet(), worn.ToHashSet());
    }

    public async Task<IReadOnlyList<SelectedTaskLink>> ReadLinksAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, tasks.Readable.Keys.ToArray(), cancellationToken)).ToDictionary(page => page.Id);
        return tasks.Ids.Where(pages.ContainsKey).Select(id => pages[id])
            .Select(page => new SelectedTaskLink(page.Id, page.Name, ProjectLink.TaskPathOf(page.PageProjectId ?? tasks.Readable[page.Id].ProjectId, page.Id))).ToList();
    }

    public async Task<SelectedRemoval> ReadRemovalAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        long[] ids = tasks.Readable.Keys.ToArray();
        IQueryable<TaskItem> below = db.Tasks.Where(task => task.Ancestors.Any(above => ids.Contains(above.AncestorId)));
        List<long> coveredIds = await below.Where(task => ids.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken);
        int subtaskCount = await below.CountAsync(task => !ids.Contains(task.Id), cancellationToken);
        return new SelectedRemoval(coveredIds.ToHashSet(), await deletionRights.FindDeletableAsync(tasks.Readable.Values.ToList(), cancellationToken), subtaskCount);
    }
}
