using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reports;

/// <summary>When a task that is closed was added and last completed, and the Start date it has.</summary>
public readonly record struct CompletedTask(long Id, long? ParentId, DateTimeOffset CreatedAt, DateTimeOffset CompletedAt, DateOnly? StartDate)
{
    /// <summary>A closed task's times.</summary>
    public static readonly Expression<Func<TaskItem, CompletedTask>> FROM_TASK = task => new CompletedTask(task.Id, task.ParentId, task.CreatedAt, task.ClosedAt!.Value, task.StartDate);
}
