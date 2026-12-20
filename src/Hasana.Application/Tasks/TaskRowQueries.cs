using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>What the database looks in beside a task to read its row: every task, those awaiting reassignment, those late today, the open due-date pauses and the links that hold a task now.</summary>
public sealed record TaskRowQueries(IQueryable<TaskItem> Tasks, IQueryable<TaskItem> ToReassign, IQueryable<TaskItem> Late, IQueryable<DueDatePause> OpenPauses, IQueryable<Dependency> Holding);
