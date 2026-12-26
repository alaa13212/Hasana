using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What the database looks in beside a task to read its row: every task, those awaiting reassignment, the open due-date pauses and the links that hold a task now, and whether a task is late today.</summary>
public sealed record TaskRowQueries(IQueryable<TaskItem> Tasks, IQueryable<TaskItem> ToReassign, Expression<Func<TaskItem, bool>> IsLate, IQueryable<DueDatePause> OpenPauses, IQueryable<Dependency> Holding);
