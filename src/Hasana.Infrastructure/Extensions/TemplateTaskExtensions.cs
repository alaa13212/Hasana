using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.TaskTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class TemplateTaskExtensions
{
    /// <summary><paramref name="tasks" /> with everything each holds loaded, but what is of a deleted project, and the names it is shown by.</summary>
    public static IQueryable<TaskTemplateTask> WithParts(this IQueryable<TaskTemplateTask> tasks) => tasks
        .Include(task => task.Assignee)
        .Include(task => task.AssigneeTeam)
        .Include(task => task.Fields).ThenInclude(value => value.CustomField)
        .Include(task => task.Tags).ThenInclude(tag => tag.Tag)
        .Include(task => task.Followers).ThenInclude(follower => follower.Person)
        .Include(task => task.Projects).ThenInclude(listing => listing.Project)
        .Include(task => task.Attachments.OrderBy(file => file.Id)).ThenInclude(file => file.AddedBy)
        .Include(task => task.BlockedBy)
        .AsSplitQuery();

    /// <summary>
    ///     The projects each of <paramref name="tasks" />, in their order, lives in: the one with <paramref name="projectId" /> and those that list it or a task above it, which are
    ///     skipped unless they are among <paramref name="usableIds" />.
    /// </summary>
    public static IReadOnlyList<TemplateTaskHomes> HomesAlong(this IEnumerable<TaskTemplateTask> tasks, long projectId, IReadOnlySet<long> usableIds) =>
        TaskTemplate.ProjectsAlong(tasks.Select(task => (task.Depth, task.Projects.Select(project => project.ProjectId))), projectId)
            .Select(ids => TemplateTaskHomes.Of(ids, usableIds.Append(projectId).ToHashSet())).ToList();
}
