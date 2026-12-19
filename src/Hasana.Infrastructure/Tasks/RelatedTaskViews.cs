using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class RelatedTaskViews(HasanaDbContext db, IVisibility visibility, IProjectAccess projects) : IRelatedTaskViews
{
    public async Task<RelatedTasksView> ReadAsync(long taskId, bool canChange, CancellationToken cancellationToken)
    {
        var linked = await db.RelatedTasks.Where(link => link.TaskId == taskId && link.Related.DeletedAt == null).OrderBy(link => link.RelatedId)
            .Select(link => new { link.Id, link.RelatedId }).ToListAsync(cancellationToken);
        if (linked.Count == 0)
            return RelatedTasksView.None;

        long[] linkedIds = linked.Select(link => link.RelatedId).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TaskItem> readable = await db.Tasks.AsNoTracking().Include(task => task.Assignee).Include(task => task.Project).Where(scope.Tasks).Where(task => linkedIds.Contains(task.Id)).ToListAsync(cancellationToken);
        HashSet<long> removable = canChange ? [] : await ChangeableAsync(readable, scope, cancellationToken);
        Dictionary<long, LinkRight> rights = linked.ToDictionary(link => link.RelatedId, link => new LinkRight(link.Id, canChange || removable.Contains(link.RelatedId)));
        IEnumerable<RelatedTaskView> open = readable.Where(task => !task.IsClosed).OrderBy(task => task.DueDate is null).ThenBy(task => task.DueDate).ThenBy(task => task.Id)
            .Select(task => ViewOf(task, rights[task.Id]));
        IEnumerable<RelatedTaskView> completed = readable.Where(task => task.IsClosed).OrderByDescending(task => task.ClosedAt).ThenBy(task => task.Id)
            .Select(task => ViewOf(task, rights[task.Id]));
        IEnumerable<RelatedTaskView> hidden = linked.Where(link => readable.All(task => task.Id != link.RelatedId)).Select(link => new RelatedTaskView(link.Id, null, null, CanRemove: canChange));
        return new RelatedTasksView([.. open, .. completed, .. hidden], readable.Count(task => task.IsClosed), readable.Count);
    }

    private static RelatedTaskView ViewOf(TaskItem task, LinkRight right) =>
        new(right.LinkId, task.Id, task.Name, task.Status, task.PendingTypeName, task.DueDate, task.Assignee is null ? null : PersonSummary.From(task.Assignee), right.CanRemove);

    /// <summary>The ids of the <paramref name="tasks" /> the caller may change, as <see cref="ITaskAccess.CanChangeAsync" /> says, in one query for the held ones and one for each team.</summary>
    private async Task<HashSet<long>> ChangeableAsync(List<TaskItem> tasks, ReadScope scope, CancellationToken cancellationToken)
    {
        HashSet<long> changeable = [];
        HashSet<long> workableTeams = [];
        foreach (long teamId in tasks.Select(task => task.Project.TeamId).Distinct())
        {
            if (await projects.CanWorkAsync(teamId, cancellationToken))
                workableTeams.Add(teamId);
        }

        changeable.UnionWith(tasks.Where(task => workableTeams.Contains(task.Project.TeamId)).Select(task => task.Id));
        long[] rest = tasks.Select(task => task.Id).Except(changeable).ToArray();
        changeable.UnionWith(await db.Tasks.Where(scope.HeldTasks).Where(task => rest.Contains(task.Id)).Select(task => task.Id).ToListAsync(cancellationToken));
        return changeable;
    }

    /// <summary>A link by its id, and whether the caller may take it off.</summary>
    private readonly record struct LinkRight(long LinkId, bool CanRemove);
}
