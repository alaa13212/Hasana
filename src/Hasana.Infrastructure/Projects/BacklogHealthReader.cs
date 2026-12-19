using Hasana.Application.Projects;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class BacklogHealthReader(HasanaDbContext db, IVisibility visibility, TimeProvider clock) : IBacklogHealthReader
{
    public async Task<BacklogHealth?> ReadAsync(long projectId, CancellationToken cancellationToken)
    {
        if (!await db.Projects.AnyAsync(project => project.Id == projectId && project.Kind == ProjectKind.Backlog, cancellationToken))
            return null;

        DateTimeOffset now = clock.GetUtcNow();
        int windowDays = await db.ReadBacklogWindowDaysAsync(cancellationToken);
        DateTimeOffset since = now.DaysBefore(windowDays);
        IQueryable<TaskItem> counted = db.Tasks.AsNoTracking().Where(task => task.ParentId == null && db.TaskHomes.Any(home => home.ProjectId == projectId && home.TaskId == task.Id));
        IQueryable<TaskItem> open = counted.Where(task => task.ClosedAt == null);
        int openCount = await open.CountAsync(cancellationToken);
        int completedCount = await counted.CountAsync(task => task.ClosedAt >= since, cancellationToken);
        return new BacklogHealth(openCount, await ReadOldestAsync(open, now, cancellationToken), completedCount, windowDays);
    }

    private async Task<OldestOpenTask?> ReadOldestAsync(IQueryable<TaskItem> open, DateTimeOffset now, CancellationToken cancellationToken)
    {
        TaskItem? oldest = await open.OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
            .Select(task => new TaskItem { Id = task.Id, Name = task.Name, CreatedAt = task.CreatedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (oldest is null)
            return null;

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        bool canRead = await db.Tasks.Where(scope.Tasks).AnyAsync(task => task.Id == oldest.Id, cancellationToken);
        int ageDays = Math.Max(0, (now - oldest.CreatedAt).Days);
        return canRead ? new OldestOpenTask(ageDays, oldest.Id, oldest.Name) : new OldestOpenTask(ageDays, null, null);
    }
}
