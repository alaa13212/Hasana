using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskFacets(HasanaDbContext db, IProjectAccess access, IVisibility visibility) : ITaskFacets
{
    public async Task<IReadOnlyList<TaskHomeView>> ReadHomesAsync(long taskId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<HomeEntry> homes = await (
                from project in db.Projects.AsNoTracking().Where(scope.Projects)
                join home in db.HomesOf(taskId) on project.Id equals home.ProjectId
                orderby project.Name, project.Id
                select new HomeEntry(project.Id, project.Name, project.TeamId, home.SectionId, home.Section == null ? null : home.Section.Name, home.TaskId != taskId))
            .ToListAsync(cancellationToken);
        List<TaskHomeView> views = new();
        foreach (IGrouping<long, HomeEntry> project in homes.GroupBy(home => home.ProjectId))
        {
            HomeEntry home = project.FirstOrDefault(entry => !entry.IsInherited) ?? project.First() with { SectionId = null, SectionName = null };
            views.Add(new TaskHomeView(home.ProjectId, home.ProjectName, home.SectionId, home.SectionName, await access.CanWorkAsync(home.TeamId, cancellationToken), home.IsInherited));
        }

        return views;
    }

    public async Task<IReadOnlyList<TaskFieldView>> ReadFieldsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken)
    {
        List<long> projectIds = homes.Select(home => home.ProjectId).ToList();
        List<CustomField> fields = await db.CustomFields.AsNoTracking().Include(field => field.Options.OrderBy(option => option.Position).ThenBy(option => option.Id))
            .Where(field => !field.IsOffList && projectIds.Contains(field.ProjectId))
            .OrderBy(field => field.Position).ThenBy(field => field.Id)
            .ToListAsync(cancellationToken);
        Dictionary<long, TaskFieldValue> values = await db.TaskFieldValues.AsNoTracking()
            .Where(value => value.TaskId == taskId)
            .ToDictionaryAsync(value => value.CustomFieldId, cancellationToken);
        return homes.SelectMany(home => fields.Where(field => field.ProjectId == home.ProjectId)
            .Select(field => ViewOf(field, values.GetValueOrDefault(field.Id)) with { ProjectName = homes.Count > 1 ? home.ProjectName : null, ProjectId = home.ProjectId })).ToList();
    }

    public async Task<IReadOnlyList<TagSummary>> ReadTagsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken)
    {
        IQueryable<long> listed = db.TagsListedBy(homes.Select(home => home.ProjectId).ToList()).Select(tag => tag.Id);
        return await db.TaskTags.AsNoTracking()
            .Where(taskTag => taskTag.TaskId == taskId && listed.Contains(taskTag.TagId))
            .OrderBy(taskTag => taskTag.Tag.Name.ToLower()).ThenBy(taskTag => taskTag.TagId)
            .Select(taskTag => new TagSummary(taskTag.TagId, taskTag.Tag.Name, taskTag.Tag.Colour))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PersonSummary>> ReadFollowersAsync(long taskId, CancellationToken cancellationToken)
    {
        List<Person> people = await db.TaskFollowers.AsNoTracking()
            .Where(follower => follower.TaskId == taskId)
            .OrderBy(follower => follower.Person.Name).ThenBy(follower => follower.PersonId)
            .Select(follower => follower.Person)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }

    public async Task<TaskDependencies> ReadDependenciesAsync(long taskId, bool canChange, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        List<DependencyEntry> blocking = await db.Dependencies.AsNoTracking().Where(dependency => dependency.BlockedTaskId == taskId)
            .Select(dependency => new DependencyEntry(dependency.BlockingTaskId, dependency.BlockingTask.Name, dependency.Type, dependency.BlockingTask.ClosedAt == null,
                readable.Any(task => task.Id == dependency.BlockingTaskId)))
            .ToListAsync(cancellationToken);
        List<DependencyEntry> blocked = await db.Dependencies.AsNoTracking().Where(dependency => dependency.BlockingTaskId == taskId)
            .Select(dependency => new DependencyEntry(dependency.BlockedTaskId, dependency.BlockedTask.Name, dependency.Type, dependency.BlockedTask.ClosedAt == null,
                readable.Any(task => task.Id == dependency.BlockedTaskId)))
            .ToListAsync(cancellationToken);
        int openBlocking = blocking.Count(entry => entry is { IsOpen: true, Type: DependencyType.FinishToStart });
        return new TaskDependencies(ViewsOf(blocking, canChange), ViewsOf(blocked, canChange), openBlocking);
    }

    private static List<DependencyView> ViewsOf(List<DependencyEntry> entries, bool canChange) =>
        entries.OrderByDescending(entry => entry.IsOpen).ThenBy(entry => entry.Name, StringComparer.Ordinal).ThenBy(entry => entry.TaskId)
            .Select(entry => new DependencyView(entry.IsReadable ? entry.TaskId : null, entry.IsReadable ? entry.Name : null, entry.Type, entry.IsOpen, canChange && entry.IsReadable)).ToList();

    private static TaskFieldView ViewOf(CustomField field, TaskFieldValue? value) =>
        new(field.Id, field.Name, field.Kind, field.Options.Select(option => new CustomFieldOptionSummary(option.Id, option.Name)).ToList(),
            value?.Text, value?.Number, value?.OptionId);

    /// <summary>The task at the other end of a dependency, whether it is open and whether the caller may read it.</summary>
    private sealed record DependencyEntry(long TaskId, string Name, DependencyType Type, bool IsOpen, bool IsReadable);

    /// <summary>A home with the project's name and team and the section's name, and whether it is that of a task above.</summary>
    private sealed record HomeEntry(long ProjectId, string ProjectName, long TeamId, long? SectionId, string? SectionName, bool IsInherited);
}
