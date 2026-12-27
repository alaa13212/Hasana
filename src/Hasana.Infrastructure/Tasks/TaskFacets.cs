using Hasana.Application.People;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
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
            HomeEntry home = project.FirstOrDefault(entry => !entry.IsInherited) ?? project.First();
            views.Add(TaskHomeView.From(new TaskHomePlace(home.ProjectId, home.ProjectName, home.SectionId, home.SectionName, home.IsInherited),
                await access.CanWorkAsync(home.TeamId, cancellationToken)));
        }

        return views;
    }

    public async Task<IReadOnlyList<TaskHomeView>> ReadHomesWithSectionsAsync(long taskId, CancellationToken cancellationToken)
    {
        IReadOnlyList<TaskHomeView> homes = await ReadHomesAsync(taskId, cancellationToken);
        long[] movable = homes.Where(home => home is { CanEdit: true, IsInherited: false }).Select(home => home.ProjectId).ToArray();
        if (movable.Length == 0)
            return homes;

        ILookup<long, SectionHeading> sections = (await db.Sections.AsNoTracking()
                .Where(section => movable.Contains(section.ProjectId))
                .OrderBy(section => section.Position)
                .ThenBy(section => section.Id)
                .Select(section => new { section.ProjectId, section.Id, section.Name })
                .ToListAsync(cancellationToken))
            .ToLookup(section => section.ProjectId, section => new SectionHeading(section.Id, section.Name));
        return homes.Select(home => home.WithSections(sections[home.ProjectId])).ToList();
    }

    public async Task<IReadOnlyList<TaskFieldView>> ReadFieldsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken)
    {
        List<long> projectIds = homes.Select(home => home.ProjectId).ToList();
        List<CustomField> fields = await db.FieldsListedBy(projectIds).AsNoTracking().Include(field => field.Options.OrderBy(option => option.Position).ThenBy(option => option.Id))
            .OrderBy(field => field.Position).ThenBy(field => field.Id)
            .ToListAsync(cancellationToken);
        Dictionary<long, TaskFieldValue> values = await db.TaskFieldValues.AsNoTracking()
            .Where(value => value.TaskId == taskId)
            .ToDictionaryAsync(value => value.CustomFieldId, cancellationToken);
        return homes.SelectMany(home => fields.Where(field => field.ProjectId == home.ProjectId)
            .Select(field => TaskFieldView.From(field, new TaskFieldReadout(values.GetValueOrDefault(field.Id), home.ProjectId, homes.Count > 1 ? home.ProjectName : null)))).ToList();
    }

    public async Task<IReadOnlyList<TagSummary>> ReadTagsAsync(long taskId, IReadOnlyList<TaskHomeView> homes, CancellationToken cancellationToken)
    {
        IQueryable<long> listed = db.TagsListedBy(homes.Select(home => home.ProjectId).ToList()).Select(tag => tag.Id);
        return await db.TaskTags.AsNoTracking()
            .Where(taskTag => taskTag.TaskId == taskId && listed.Contains(taskTag.TagId))
            .OrderBy(taskTag => taskTag.Tag.Name.ToLower()).ThenBy(taskTag => taskTag.TagId)
            .Select(taskTag => taskTag.Tag)
            .Select(TagSummary.FROM_TAG)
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
        IQueryable<Dependency> dependencies = db.Dependencies.AsNoTracking().Where(dependency => dependency.BlockedTaskId == taskId || dependency.BlockingTaskId == taskId);
        if (!await dependencies.AnyAsync(cancellationToken))
            return TaskDependencies.None;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        IQueryable<TaskItem> held = db.Tasks.Where(scope.HeldTasks);
        List<DependencyEntry> entries = await dependencies
            .Select(dependency => new
            {
                IsBlocking = dependency.BlockedTaskId == taskId,
                OtherId = dependency.BlockedTaskId == taskId ? dependency.BlockingTaskId : dependency.BlockedTaskId,
                Name = dependency.BlockedTaskId == taskId ? dependency.BlockingTask.Name : dependency.BlockedTask.Name,
                IsOpen = (dependency.BlockedTaskId == taskId ? dependency.BlockingTask.ClosedAt : dependency.BlockedTask.ClosedAt) == null,
                TeamId = dependency.BlockedTaskId == taskId ? dependency.BlockingTask.Project.TeamId : dependency.BlockedTask.Project.TeamId,
                dependency.Type,
            })
            .Select(side => new DependencyEntry(side.IsBlocking, side.OtherId, side.Name, side.Type, side.IsOpen, readable.Any(task => task.Id == side.OtherId),
                side.TeamId, held.Any(task => task.Id == side.OtherId)))
            .ToListAsync(cancellationToken);
        HashSet<long> workedTeams = new();
        foreach (long teamId in entries.Select(entry => entry.TeamId).Distinct())
        {
            if (await access.CanWorkAsync(teamId, cancellationToken))
                workedTeams.Add(teamId);
        }

        entries = entries.Select(entry => entry with { CanChange = entry.IsReadable && (canChange || entry.IsHeld || workedTeams.Contains(entry.TeamId)) }).ToList();
        List<DependencyEntry> blocking = entries.Where(entry => entry.IsBlocking).ToList();
        List<DependencyEntry> blocked = entries.Where(entry => !entry.IsBlocking).ToList();
        int openBlocking = blocking.Count(entry => entry is { IsOpen: true, Type: DependencyType.FinishToStart });
        return new TaskDependencies(ViewsOf(blocking), ViewsOf(blocked), openBlocking);
    }

    private static List<DependencyView> ViewsOf(List<DependencyEntry> entries) =>
        entries.Select(entry => DependencyView.From(new DependencySide(entry.TaskId, entry.Name, entry.Type, entry.IsOpen, entry.IsReadable), entry.CanChange))
            .OrderByDescending(view => view.IsOpen).ThenBy(view => view.TaskId is null).ThenBy(view => view.Name, StringComparer.Ordinal).ThenBy(view => view.TaskId).ThenBy(view => view.Type).ToList();

    /// <summary>The task at the other end of a dependency, whether it blocks the task asked about, whether it is open, whether the caller may read it, the team of its project, whether the caller holds it and whether the caller may change the dependency.</summary>
    private sealed record DependencyEntry(bool IsBlocking, long TaskId, string Name, DependencyType Type, bool IsOpen, bool IsReadable, long TeamId, bool IsHeld)
    {
        public bool CanChange { get; init; }
    }

    /// <summary>A home with the project's name and team and the section's name, and whether it is that of a task above.</summary>
    private sealed record HomeEntry(long ProjectId, string ProjectName, long TeamId, long? SectionId, string? SectionName, bool IsInherited);
}
