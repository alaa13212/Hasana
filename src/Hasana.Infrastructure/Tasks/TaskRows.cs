using System.Linq.Expressions;
using Hasana.Application.People;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskRows(HasanaDbContext db) : ITaskRows
{
    public async Task<List<SectionView>> ReadAsync<TItem>(TaskRowsSource<TItem> source, IReadOnlyList<TaskRowsSection> sections, CancellationToken cancellationToken)
    {
        List<SectionedRow> rows = await source.Items
            .WherePart(source.Task, source.Reader.Scope.Tasks)
            .Select(SectionedRowOf(source))
            .ToListAsync(cancellationToken);
        ILookup<long?, TaskRow> bySection = rows.ToLookup(row => row.SectionId, row => row.Row);
        return
        [
            new SectionView(null, null, bySection[null].ToList()),
            .. sections.Select(section => new SectionView(section.Id, section.Name, bySection[section.Id].ToList())),
        ];
    }

    private Expression<Func<TItem, SectionedRow>> SectionedRowOf<TItem>(TaskRowsSource<TItem> source)
    {
        DateOnly today = source.Reader.Today;
        Expression<Func<TaskItem, TaskRow>> rowOf = task => new TaskRow(task.Id, task.Name, task.Status, db.Tasks.Count(subtask => subtask.ParentId == task.Id),
            task.Assignee == null ? null : new PersonSummary(task.Assignee.Id, task.Assignee.Name, task.Assignee.Email), task.Review != null,
            db.TasksToReassign.Any(left => left.Id == task.Id), task.DueDate, task.OriginalDueDate, task.ManualPushCount,
            task.ClosedAt == null && task.DueDate != null && task.DueDate < today && !db.DueDatePauses.Any(pause => pause.TaskId == task.Id && pause.ResumedAt == null),
            task.ClosedAt == null && db.DueDatePauses.Any(pause => pause.TaskId == task.Id && pause.ResumedAt == null));
        Expression<Func<long?, TaskRow, SectionedRow>> sectionedRowOf = (sectionId, row) => new SectionedRow(sectionId, row);
        ParameterExpression item = source.Task.Parameters[0];
        Expression section = Expression.Invoke(source.SectionId, item);
        Expression row = Expression.Invoke(rowOf, source.Task.Body);
        return Expression.Lambda<Func<TItem, SectionedRow>>(Expression.Invoke(sectionedRowOf, section, row), item);
    }

    /// <summary>A task row and the id of the section it sits in.</summary>
    private sealed record SectionedRow(long? SectionId, TaskRow Row);
}
