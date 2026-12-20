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
        List<TaskHomeEntry> homes = await (
                from project in db.Projects.AsNoTracking().Where(scope.Projects)
                join home in db.HomesOf(taskId) on project.Id equals home.ProjectId
                orderby project.Name, project.Id
                select new TaskHomeEntry(project.Id, project.Name, project.TeamId, home.SectionId, home.Section == null ? null : home.Section.Name, home.TaskId != taskId))
            .ToListAsync(cancellationToken);
        List<TaskHomeView> views = new();
        foreach (IGrouping<long, TaskHomeEntry> project in homes.GroupBy(home => home.ProjectId))
        {
            TaskHomeEntry home = project.FirstOrDefault(entry => !entry.IsInherited) ?? project.First() with { SectionId = null, SectionName = null };
            views.Add(TaskHomeView.From(home, await access.CanWorkAsync(home.TeamId, cancellationToken)));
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
            .Select(field => TaskFieldView.From(field, values.GetValueOrDefault(field.Id)) with { ProjectName = homes.Count > 1 ? home.ProjectName : null, ProjectId = home.ProjectId })).ToList();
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
        IQueryable<TaskItem> held = db.Tasks.Where(scope.HeldTasks);
        List<DependencyEntry> entries = await db.Dependencies.AsNoTracking().Where(dependency => dependency.BlockedTaskId == taskId || dependency.BlockingTaskId == taskId)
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
        entries.OrderByDescending(entry => entry.IsOpen).ThenBy(entry => entry.Name, StringComparer.Ordinal).ThenBy(entry => entry.TaskId)
            .Select(DependencyView.From).ToList();
}
