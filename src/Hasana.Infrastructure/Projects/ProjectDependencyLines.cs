using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectDependencyLines(HasanaDbContext db, IDependencyConflicts conflicts, ITaskRows taskRows, ITaskAccess access) : IProjectDependencyLines
{
    public async Task<ProjectDependencies> ReadAsync(DependencyLinesRequest request, CancellationToken cancellationToken)
    {
        long[] shownIds = request.Shown.Select(task => task.Id).ToArray();
        HashSet<long> dated = request.Shown.Where(task => task.DueDate is not null).Select(task => task.Id).ToHashSet();
        List<WaitingLink> links = await db.Dependencies.Where(link => shownIds.Contains(link.BlockedTaskId))
            .Select(link => new WaitingLink(link.BlockingTaskId, link.BlockedTaskId, link.BlockingTask.ClosedAt == null && link.BlockedTask.ClosedAt == null))
            .ToListAsync(cancellationToken);
        long[] blockingIds = links.Select(link => link.BlockingTaskId).Distinct().ToArray();
        HashSet<long> readable = (await db.Tasks.Where(request.Reader.Scope.Tasks).Where(task => blockingIds.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken)).ToHashSet();
        long[] knownIds = links.Where(link => dated.Contains(link.BlockedTaskId) && readable.Contains(link.BlockingTaskId)).Select(link => link.BlockingTaskId).Distinct().ToArray();
        List<TaskRow> outside = await taskRows.ReadRowsAsync(OutsideOf(request, knownIds.Except(shownIds).ToArray()), request.Reader.Today, cancellationToken);
        long[] datedIds = [.. dated];
        long[] outsideIds = outside.Select(task => task.Id).ToArray();
        List<TaskPage> outsidePages = await db.ReadTaskPagesAsync(request.Reader.Scope, outsideIds, cancellationToken);
        long[] barIds = [.. datedIds, .. outsideIds];
        IQueryable<Dependency> drawn = db.Dependencies.Where(link =>
            (datedIds.Contains(link.BlockedTaskId) && knownIds.Contains(link.BlockingTaskId)) || (outsideIds.Contains(link.BlockedTaskId) && barIds.Contains(link.BlockingTaskId)));
        return new ProjectDependencies
        {
            Lines = await conflicts.ReadLinesAsync(drawn, cancellationToken),
            OutsideTasks = outside.OrderBy(row => row.StartDate ?? row.DueDate).ThenBy(row => row.Id).ToList(),
            OutsideProjectNames = outsidePages.Where(page => page.PageProjectName is not null).ToDictionary(page => page.Id, page => page.PageProjectName!),
            TaskIdsWaitingOnPrivate = links.Where(link => link.IsOpen && !readable.Contains(link.BlockingTaskId)).Select(link => link.BlockedTaskId).Distinct().ToList(),
            ChangeableTaskIds = await access.FindChangeableAsync(db.Tasks.Where(task => barIds.Contains(task.Id)), cancellationToken),
        };
    }

    /// <summary>The dated ones of the tasks with <paramref name="blockingIds" /> in no list of the project, themselves or through a task above, open ones alone when the project shows no others.</summary>
    private IQueryable<TaskItem> OutsideOf(DependencyLinesRequest request, long[] blockingIds)
    {
        long projectId = request.ProjectId;
        IQueryable<TaskItem> outside = db.Tasks.Where(task => blockingIds.Contains(task.Id) && task.DueDate != null
                                                                                          && !task.Homes.Any(home => home.ProjectId == projectId)
                                                                                          && !task.Ancestors.Any(above => above.Ancestor.Homes.Any(home => home.ProjectId == projectId)));
        return request.IsOpenOnly ? outside.Where(task => task.ClosedAt == null) : outside;
    }

    /// <summary>What a task shown waits on, and whether both tasks are open.</summary>
    private sealed record WaitingLink(long BlockingTaskId, long BlockedTaskId, bool IsOpen);
}
