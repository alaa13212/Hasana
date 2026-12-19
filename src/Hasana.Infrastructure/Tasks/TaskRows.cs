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
        List<SectionedTaskRow> rows = await source.Items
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

    public Task<List<SectionedTaskRow>> ReadPageAsync<TItem>(TaskRowsSource<TItem> source, TaskRowsWindow window, CancellationToken cancellationToken) =>
        source.Items
            .WherePart(source.Task, source.Reader.Scope.Tasks)
            .Skip(window.Offset)
            .Take(window.Count)
            .Select(SectionedRowOf(source))
            .ToListAsync(cancellationToken);

    public Task<List<TaskRow>> ReadRowsAsync(IQueryable<TaskItem> tasks, DateOnly today, CancellationToken cancellationToken) =>
        tasks.Select(RowOf(today)).ToListAsync(cancellationToken);

    private Expression<Func<TItem, SectionedTaskRow>> SectionedRowOf<TItem>(TaskRowsSource<TItem> source)
    {
        Expression<Func<TaskItem, TaskRow>> rowOf = RowOf(source.Reader.Today);
        Expression<Func<long?, TaskRow, SectionedTaskRow>> sectionedRowOf = (sectionId, row) => new SectionedTaskRow(sectionId, row);
        ParameterExpression item = source.Task.Parameters[0];
        Expression section = Expression.Invoke(source.SectionId, item);
        Expression row = Expression.Invoke(rowOf, source.Task.Body);
        return Expression.Lambda<Func<TItem, SectionedTaskRow>>(Expression.Invoke(sectionedRowOf, section, row), item);
    }

    private Expression<Func<TaskItem, TaskRow>> RowOf(DateOnly today) => task => new TaskRow(task.Id, task.Name, task.Status, db.Tasks.Count(subtask => subtask.ParentId == task.Id),
            task.Assignee == null ? null : new PersonSummary(task.Assignee.Id, task.Assignee.Name, task.Assignee.Email), task.Review != null,
            db.TasksToReassign.Any(left => left.Id == task.Id), task.DueDate, task.OriginalDueDate, task.ManualPushCount,
            db.TasksLateOn(today).Any(late => late.Id == task.Id),
            task.ClosedAt == null && db.OpenDueDatePauses.Any(pause => pause.TaskId == task.Id), task.PendingTypeName, task.StartDate,
            db.Dependencies.Count(dependency => dependency.BlockedTaskId == task.Id && dependency.Type == DependencyType.FinishToStart && dependency.BlockingTask.ClosedAt == null));
}
