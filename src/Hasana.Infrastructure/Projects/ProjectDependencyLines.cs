using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDependencyLines(HasanaDbContext db, IDependencyConflicts conflicts, ITaskRows taskRows, ITaskAccess access) : IProjectDependencyLines
{
    public async Task<ProjectDependencies> ReadAsync(DependencyLinesRequest request, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> readable = db.Tasks.Where(request.Reader.Scope.Tasks);
        IQueryable<TaskItem> shown = request.Shown;
        IQueryable<TaskItem> dated = shown.Where(task => task.DueDate != null);
        IQueryable<TaskItem> outside = OutsideOf(request, readable.Where(task => task.LinksToBlockedTasks.Any(link => dated.Any(blocked => blocked.Id == link.BlockedTaskId))));
        IQueryable<Dependency> drawn = db.Dependencies.Where(link =>
            (dated.Any(task => task.Id == link.BlockedTaskId) && readable.Any(task => task.Id == link.BlockingTaskId))
            || (outside.Any(task => task.Id == link.BlockedTaskId) && (dated.Any(task => task.Id == link.BlockingTaskId) || outside.Any(task => task.Id == link.BlockingTaskId))));
        List<long> waitingOnPrivate = await db.Dependencies
            .Where(link => link.BlockingTask.ClosedAt == null && link.BlockedTask.ClosedAt == null
                                                              && shown.Any(task => task.Id == link.BlockedTaskId) && !readable.Any(task => task.Id == link.BlockingTaskId))
            .Select(link => link.BlockedTaskId)
            .Distinct()
            .ToListAsync(cancellationToken);
        IEnumerable<TaskRow> outsideRows = await taskRows.ReadRowsAsync(outside, request.Reader.Today, cancellationToken);
        HashSet<long> changeable = [.. await access.FindChangeableAsync(dated, cancellationToken), .. await access.FindChangeableAsync(outside, cancellationToken)];
        return new ProjectDependencies
        {
            Lines = await conflicts.ReadLinesAsync(drawn, cancellationToken),
            OutsideTasks = outsideRows.OrderBy(row => row.StartDate ?? row.DueDate).ThenBy(row => row.Id).ToList(),
            TaskIdsWaitingOnPrivate = waitingOnPrivate,
            ChangeableTaskIds = changeable,
        };
    }

    /// <summary>The dated ones of <paramref name="blocking" /> in no list of the project, themselves or through a task above, open ones alone when the project shows no others.</summary>
    private static IQueryable<TaskItem> OutsideOf(DependencyLinesRequest request, IQueryable<TaskItem> blocking)
    {
        long projectId = request.ProjectId;
        IQueryable<TaskItem> outside = blocking.Where(task => task.DueDate != null
                                                              && !task.Homes.Any(home => home.ProjectId == projectId)
                                                              && !task.Ancestors.Any(above => above.Ancestor.Homes.Any(home => home.ProjectId == projectId)));
        return request.IsOpenOnly ? outside.Where(task => task.ClosedAt == null) : outside;
    }
}
