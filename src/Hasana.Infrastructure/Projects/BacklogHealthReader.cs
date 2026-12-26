using Hasana.Application.Projects;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class BacklogHealthReader(HasanaDbContext db, IVisibility visibility, TimeProvider clock) : IBacklogHealthReader
{
    public async Task<IReadOnlyDictionary<long, BacklogHealth>> ReadAsync(IReadOnlyCollection<long> projectIds, CancellationToken cancellationToken)
    {
        if (projectIds.Count == 0)
            return new Dictionary<long, BacklogHealth>();

        DateTimeOffset now = clock.GetUtcNow();
        int windowDays = await db.ReadBacklogWindowDaysAsync(cancellationToken);
        DateTimeOffset since = now.DaysBefore(windowDays);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        IQueryable<TaskItem> counted = db.Tasks.AsNoTracking().Where(task => task.ParentId == null);
        IQueryable<TaskItem> open = counted.Where(task => task.ClosedAt == null);
        IQueryable<TaskItem> completed = counted.Where(CompletionWindow.ClosedSince(since));
        IQueryable<TaskHome> homes = db.TaskHomes;
        List<Counted> read = await db.Projects.Where(project => projectIds.Contains(project.Id)).Select(project => new Counted
        {
            ProjectId = project.Id,
            OpenCount = open.Count(task => homes.Any(home => home.ProjectId == project.Id && home.TaskId == task.Id)),
            CompletedCount = completed.Count(task => homes.Any(home => home.ProjectId == project.Id && home.TaskId == task.Id)),
            Oldest = open.Where(task => homes.Any(home => home.ProjectId == project.Id && home.TaskId == task.Id)).OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
                .Select(task => new Candidate(task.Id, task.Name, task.CreatedAt, readable.Any(item => item.Id == task.Id)))
                .FirstOrDefault(),
        }).ToListAsync(cancellationToken);
        return read.ToDictionary(project => project.ProjectId, project => new BacklogHealth(project.OpenCount, OldestOf(project.Oldest, now), project.CompletedCount, windowDays));
    }

    private static OldestOpenTask? OldestOf(Candidate? oldest, DateTimeOffset now)
    {
        if (oldest is null)
            return null;

        int ageDays = Math.Max(0, (now - oldest.CreatedAt).Days);
        return oldest.IsReadable ? new OldestOpenTask(ageDays, oldest.Id, oldest.Name) : new OldestOpenTask(ageDays, null, null);
    }

    private sealed record Candidate(long Id, string Name, DateTimeOffset CreatedAt, bool IsReadable);

    /// <summary>What is counted of one Backlog.</summary>
    private sealed class Counted
    {
        public long ProjectId { get; init; }

        public int OpenCount { get; init; }

        public int CompletedCount { get; init; }

        public Candidate? Oldest { get; init; }
    }
}
