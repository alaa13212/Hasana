using Hasana.Application.Extensions;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TagService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IProjectAccess access, ITaskFacets facets, IVisibility visibility, ITaskTagging tagging, ISharedReads reads) : ITagService
{
    public async Task<IReadOnlyList<ProjectTagView>> GetProjectTagsAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Tag> tags = await InNameOrder(db.TagsListedBy([projectId]).AsNoTracking().Include(tag => tag.Listings)).ToListAsync(cancellationToken);
        List<long> otherIds = tags.SelectMany(tag => tag.Listings).Select(listing => listing.ProjectId).Where(id => id != projectId).Distinct().ToList();
        List<long> liveIds = await db.Projects.Where(project => otherIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken);
        List<TagProject> readable = await db.Projects.Where(scope.Projects)
            .Where(project => otherIds.Contains(project.Id))
            .OrderBy(project => project.Name).ThenBy(project => project.Id)
            .Select(TagProject.FROM_PROJECT)
            .ToListAsync(cancellationToken);
        return tags.Select(tag =>
        {
            HashSet<long> others = tag.Listings.Select(listing => listing.ProjectId).Where(id => id != projectId && liveIds.Contains(id)).ToHashSet();
            List<string> names = readable.Where(project => others.Contains(project.Id)).Select(project => project.Name).ToList();
            return ProjectTagView.From(tag, new ProjectTagReadout(names, names.Count < others.Count));
        }).ToList();
    }

    public async Task CreateTagAsync(NewProjectTagForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeProjectAsync(form.ProjectId, () => ListAsync(form.ProjectId, form.Name.Trim(), cancellationToken), cancellationToken);
    }

    public async Task EditTagAsync(EditTagForm form, CancellationToken cancellationToken)
    {
        long projectId = await FindProjectToChangeAsync(form.TagId, cancellationToken);
        RefusalRules.Enforce(form);
        await changes.ChangeProjectAsync(projectId, async () =>
        {
            Tag tag = await db.Tags.Include(item => item.Listings).SingleOrDefaultAsync(item => item.Id == form.TagId, cancellationToken)
                      ?? throw new RefusedException(Refusal.UnknownTag);
            if (tag.Listings.All(listing => listing.ProjectId != projectId))
                throw new RefusedException(Refusal.UnknownTag);

            string name = form.Name.Trim();
            if (name != tag.Name && await db.Tags.Where(other => other.Id != tag.Id).WhereNameIs(other => other.Name, name).AnyAsync(cancellationToken))
                throw new RefusedException(Refusal.DuplicateTagName);

            tag.Name = name;
            tag.Colour = form.Colour;
        }, cancellationToken);
    }

    public async Task RemoveProjectTagAsync(ProjectTagForm form, CancellationToken cancellationToken) =>
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Tag? tag = await db.TagsListedBy([form.ProjectId]).Include(item => item.Listings).SingleOrDefaultAsync(item => item.Id == form.TagId, cancellationToken);
            if (tag is null)
                return;

            db.ProjectTags.Remove(tag.Listings.Single(listing => listing.ProjectId == form.ProjectId));
            if (!await db.FormerProjectTags.AnyAsync(former => former.ProjectId == form.ProjectId && former.TagId == tag.Id, cancellationToken))
                db.FormerProjectTags.Add(new FormerProjectTag { ProjectId = form.ProjectId, TagId = tag.Id });
        }, cancellationToken);

    public Task<TaskTagChoices> GetTaskTagChoicesAsync(TaskTagQuery query, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        TaskItem task = await tasks.FindForChangeAsync(query.TaskId, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await facets.ReadHomesAsync(task.Id, cancellationToken);
        List<TagSummary> offered = await InNameOrder(db.TagsListedBy(homes.Select(home => home.ProjectId).ToList()))
            .Select(TagSummary.FROM_TAG)
            .ToListAsync(cancellationToken);
        TaskHomeView? target = NewTagHome(homes, [query.OpenedFromProjectId, task.ProjectId]);
        return new TaskTagChoices(offered, target is null ? null : TagProject.From(target));
    });

    public async Task AddTagAsync(AddTagForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            await RequireOfferedAsync(task.Id, form.TagId, cancellationToken);
            await tagging.PutOnAsync([form.TagId], [task.Id], cancellationToken);
        }, cancellationToken);

    public async Task AddNewTagAsync(NewTaskTagForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskHomeView home = NewTagHome(await facets.ReadHomesAsync(task.Id, cancellationToken), [form.OpenedFromProjectId, task.ProjectId])
                                ?? throw new RefusedException(Refusal.ProjectChangeNotAllowed);
            Tag tag = await ListAsync(home.ProjectId, form.Name.Trim(), cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            await tagging.PutOnAsync([tag.Id], [task.Id], cancellationToken);
        }, cancellationToken);
    }

    public async Task RemoveTagAsync(RemoveTagForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            await RequireOfferedAsync(task.Id, form.TagId, cancellationToken);
            await tagging.TakeOffAsync(form.TagId, [task.Id], cancellationToken);
        }, cancellationToken);

    private static IOrderedQueryable<Tag> InNameOrder(IQueryable<Tag> tags) => tags.OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id);

    /// <summary>The first of <paramref name="preferred" /> that is a home whose project the caller may change.</summary>
    private static TaskHomeView? NewTagHome(IReadOnlyList<TaskHomeView> homes, IEnumerable<long?> preferred) =>
        preferred.Select(projectId => homes.FirstOrDefault(home => home.ProjectId == projectId && home.CanEdit)).FirstOrDefault(home => home is not null);

    /// <summary>Refuses with <see cref="Refusal.UnknownTag" /> unless a home of the task that the caller may read lists the tag.</summary>
    private async Task RequireOfferedAsync(long taskId, long tagId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (!await db.OfferedTags(scope, db.Tasks.Where(task => task.Id == taskId)).AnyAsync(offered => offered.TagId == tagId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTag);
    }

    /// <summary>
    ///     A project the caller works on that lists the tag; refuses with <see cref="Refusal.UnknownTag" /> when they may read
    ///     none that lists it.
    /// </summary>
    private async Task<long> FindProjectToChangeAsync(long tagId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TagListingProject> listing = await db.Projects.Where(scope.Projects)
            .Where(project => db.ProjectTags.Any(listed => listed.ProjectId == project.Id && listed.TagId == tagId))
            .Select(project => new TagListingProject(project.Id, project.TeamId))
            .ToListAsync(cancellationToken);
        if (listing.Count == 0)
            throw new RefusedException(Refusal.UnknownTag);

        foreach (TagListingProject project in listing)
        {
            if (await access.CanWorkAsync(project.TeamId, cancellationToken))
                return project.Id;
        }

        throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    /// <summary>Puts the tag named <paramref name="name" /> on the project's list, making the tag when there is none.</summary>
    private async Task<Tag> ListAsync(long projectId, string name, CancellationToken cancellationToken)
    {
        Tag tag = await db.Tags.Include(item => item.Listings).FindOrMakeAsync(name, () => db.TagsListedBy([projectId]).Select(item => item.Colour).ToListAsync(cancellationToken), cancellationToken);
        if (tag.Listings.All(listing => listing.ProjectId != projectId))
            db.ProjectTags.Add(new ProjectTag { ProjectId = projectId, Tag = tag });

        return tag;
    }

    /// <summary>A project that lists a tag, and the team that owns it.</summary>
    private sealed record TagListingProject(long Id, long TeamId);
}
