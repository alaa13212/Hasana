using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class MemberLoadReader(HasanaDbContext db) : IMemberLoadReader
{
    public Task<int> ReadMemberCapacityAsync(CancellationToken cancellationToken) =>
        db.Organisations.AsNoTracking().Select(organisation => organisation.MemberCapacity).SingleAsync(cancellationToken);

    public Task<Dictionary<long, int>> ReadOpenTasksAsync(IQueryable<long> personIds, CancellationToken cancellationToken) =>
        OpenAssignedTasks()
            .Where(task => personIds.Contains(task.AssigneeId!.Value))
            .GroupBy(task => task.AssigneeId!.Value)
            .Select(group => new { PersonId = group.Key, OpenTasks = group.Count() })
            .ToDictionaryAsync(row => row.PersonId, row => row.OpenTasks, cancellationToken);

    public Task<Dictionary<long, TaskLoadCounts>> ReadTaskCountsAsync(long[] memberIds, DateOnly weekEnd, CancellationToken cancellationToken) =>
        OpenAssignedTasks()
            .Where(task => memberIds.Contains(task.AssigneeId!.Value))
            .GroupBy(task => task.AssigneeId!.Value)
            .Select(group => new TaskLoadCounts(
                group.Key,
                group.Count(),
                group.Count(task => task.DueDate != null && task.DueDate <= weekEnd),
                group.Count(task => task.Status == WorkStatus.InReview || task.Status == WorkStatus.AwaitingDecision)))
            .ToDictionaryAsync(counts => counts.PersonId, cancellationToken);

    private IQueryable<TaskItem> OpenAssignedTasks() =>
        db.Tasks.AsNoTracking().Where(task => task.ClosedAt == null && task.AssigneeId != null);
}
