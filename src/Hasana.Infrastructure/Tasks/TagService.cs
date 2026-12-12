using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TagService(HasanaDbContext db, ITaskAccess tasks, IProjectAccess access, ITaskFacets facets, IVisibility visibility, IActivityLog activity) : ITagService
{
    public async Task<IReadOnlyList<ProjectTagView>> GetProjectTagsAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Tag> tags = await InNameOrder(db.TagsListedBy([projectId]).AsNoTracking().Include(tag => tag.Listings)).ToListAsync(cancellationToken);
        List<long> otherIds = tags.SelectMany(tag => tag.Listings).Select(listing => listing.ProjectId).Where(id => id != projectId).Distinct().ToList();
        List<TagProject> readable = await db.Projects.Where(scope.Projects)
            .Where(project => otherIds.Contains(project.Id))
            .OrderBy(project => project.Name).ThenBy(project => project.Id)
            .Select(project => new TagProject(project.Id, project.Name))
            .ToListAsync(cancellationToken);
        return tags.Select(tag =>
        {
            HashSet<long> others = tag.Listings.Select(listing => listing.ProjectId).Where(id => id != projectId).ToHashSet();
            List<string> names = readable.Where(project => others.Contains(project.Id)).Select(project => project.Name).ToList();
            return new ProjectTagView(tag.Id, tag.Name, tag.Colour, names, names.Count < others.Count);
        }).ToList();
    }

    public async Task CreateTagAsync(NewProjectTagForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
            await ListAsync(form.ProjectId, form.Name.Trim(), cancellationToken);
        });
    }

    public async Task EditTagAsync(EditTagForm form, CancellationToken cancellationToken)
    {
        Tag tag = await FindForChangeAsync(form.TagId, cancellationToken);
        RefusalRules.Enforce(form);
        string name = form.Name.Trim();
        if (name != tag.Name && await db.Tags.Where(other => other.Id != tag.Id).WhereNameIs(other => other.Name, name).AnyAsync(cancellationToken))
            throw new RefusedException(Refusal.DuplicateTagName);

        tag.Name = name;
        tag.Colour = form.Colour;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsDuplicate())
        {
            throw new RefusedException(Refusal.DuplicateTagName);
        }
    }

    public async Task RemoveProjectTagAsync(ProjectTagForm form, CancellationToken cancellationToken) =>
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
            Tag? tag = await db.TagsListedBy([form.ProjectId]).Include(item => item.Listings).SingleOrDefaultAsync(item => item.Id == form.TagId, cancellationToken);
            if (tag is null)
                return;

            db.ProjectTags.Remove(tag.Listings.Single(listing => listing.ProjectId == form.ProjectId));
            await db.SaveChangesAsync(cancellationToken);
        });

    public async Task<TaskTagChoices> GetTaskTagChoicesAsync(TaskTagQuery query, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.FindForChangeAsync(query.TaskId, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await ReadHomesAsync(task, cancellationToken);
        List<TagSummary> offered = await InNameOrder(db.TagsListedBy(homes.Select(home => home.ProjectId).ToList()))
            .Select(tag => new TagSummary(tag.Id, tag.Name, tag.Colour))
            .ToListAsync(cancellationToken);
        TaskHomeView? target = NewTagHome(homes, [query.OpenedFromProjectId, task.ProjectId]);
        return new TaskTagChoices(offered, target is null ? null : new TagProject(target.ProjectId, target.ProjectName));
    }

    public async Task AddTagAsync(AddTagForm form, CancellationToken cancellationToken) =>
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            await PutAsync(task, await FindOfferedAsync(task, form.TagId, cancellationToken), cancellationToken);
        });

    public async Task AddNewTagAsync(NewTaskTagForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            TaskHomeView home = NewTagHome(await ReadHomesAsync(task, cancellationToken), [form.OpenedFromProjectId, task.ProjectId])
                                ?? throw new RefusedException(Refusal.ProjectChangeNotAllowed);
            await PutAsync(task, await ListAsync(home.ProjectId, form.Name.Trim(), cancellationToken), cancellationToken);
        });
    }

    public async Task RemoveTagAsync(RemoveTagForm form, CancellationToken cancellationToken) =>
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            Tag tag = await FindOfferedAsync(task, form.TagId, cancellationToken);
            TaskTag? taskTag = await db.TaskTags.SingleOrDefaultAsync(item => item.TaskId == task.Id && item.TagId == tag.Id, cancellationToken);
            if (taskTag is null)
                return;

            db.TaskTags.Remove(taskTag);
            activity.Record(task, new ActivityChange(ActivityKind.TagRemoved, From: tag.Name, TargetId: tag.Id));
            await db.SaveChangesAsync(cancellationToken);
        });

    private static IOrderedQueryable<Tag> InNameOrder(IQueryable<Tag> tags) => tags.OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id);

    /// <summary>The first of <paramref name="preferred" /> that is a home whose project the caller may change.</summary>
    private static TaskHomeView? NewTagHome(IReadOnlyList<TaskHomeView> homes, IEnumerable<long?> preferred) =>
        preferred.Select(projectId => homes.FirstOrDefault(home => home.ProjectId == projectId && home.CanEdit)).FirstOrDefault(home => home is not null);

    private async Task<IReadOnlyList<TaskHomeView>> ReadHomesAsync(TaskItem task, CancellationToken cancellationToken) =>
        await facets.ReadHomesAsync(await db.ReadTopLevelTaskIdAsync(task, cancellationToken), cancellationToken);

    /// <summary>The tag with <paramref name="tagId" />, when a home of the task that the caller may read lists it.</summary>
    private async Task<Tag> FindOfferedAsync(TaskItem task, long tagId, CancellationToken cancellationToken)
    {
        IReadOnlyList<TaskHomeView> homes = await ReadHomesAsync(task, cancellationToken);
        return await db.TagsListedBy(homes.Select(home => home.ProjectId).ToList()).SingleOrDefaultAsync(tag => tag.Id == tagId, cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownTag);
    }

    /// <summary>
    ///     The tag with <paramref name="tagId" /> and its listings, tracked, when the caller may change one of the projects that list
    ///     it; refuses with <see cref="Refusal.UnknownTag" /> when they may read none of them.
    /// </summary>
    private async Task<Tag> FindForChangeAsync(long tagId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<long> teamIds = await db.Projects.Where(scope.Projects)
            .Where(project => db.ProjectTags.Any(listing => listing.ProjectId == project.Id && listing.TagId == tagId))
            .Select(project => project.TeamId)
            .Distinct()
            .ToListAsync(cancellationToken);
        if (teamIds.Count == 0)
            throw new RefusedException(Refusal.UnknownTag);

        foreach (long teamId in teamIds)
        {
            if (await access.CanWorkAsync(teamId, cancellationToken))
                return await db.Tags.Include(tag => tag.Listings).SingleAsync(tag => tag.Id == tagId, cancellationToken);
        }

        throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    /// <summary>Puts the tag named <paramref name="name" /> on the project's list and saves, making the tag when there is none.</summary>
    private async Task<Tag> ListAsync(long projectId, string name, CancellationToken cancellationToken)
    {
        Tag? tag = await db.Tags.Include(item => item.Listings).WhereNameIs(item => item.Name, name).SingleOrDefaultAsync(cancellationToken);
        if (tag is null)
        {
            List<TagColour> taken = await db.TagsListedBy([projectId]).Select(item => item.Colour).ToListAsync(cancellationToken);
            tag = new Tag { Name = name, Colour = Tag.LeastUsedColour(taken) };
        }

        if (tag.Listings.All(listing => listing.ProjectId != projectId))
            db.ProjectTags.Add(new ProjectTag { ProjectId = projectId, Tag = tag });

        await db.SaveChangesAsync(cancellationToken);
        return tag;
    }

    /// <summary>Puts <paramref name="tag" /> on <paramref name="task" /> and saves, unless it is there.</summary>
    private async Task PutAsync(TaskItem task, Tag tag, CancellationToken cancellationToken)
    {
        if (await db.TaskTags.AnyAsync(taskTag => taskTag.TaskId == task.Id && taskTag.TagId == tag.Id, cancellationToken))
            return;

        db.TaskTags.Add(new TaskTag { TaskId = task.Id, TagId = tag.Id });
        activity.Record(task, new ActivityChange(ActivityKind.TagAdded, To: tag.Name, TargetId: tag.Id));
        await db.SaveChangesAsync(cancellationToken);
    }
}
