using System.Linq.Expressions;
using Hasana.Application.Calendar;
using Hasana.Application.People;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskRows(HasanaDbContext db, IVisibility visibility, IWorkingCalendarService calendar, TimeProvider clock) : ITaskRows
{
    public async Task<List<SectionView>> ReadAsync<TItem>(TaskRowsSource<TItem> source, IReadOnlyList<SectionHeading> sections, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        DateOnly today = new WorkingCalendar(await calendar.GetCalendarSettingsAsync(cancellationToken), clock).Today;
        List<SectionedRow> rows = await source.Items
            .WherePart(source.Task, scope.Tasks)
            .Select(SectionedRowOf(source, today))
            .ToListAsync(cancellationToken);
        ILookup<long?, TaskRow> bySection = rows.ToLookup(row => row.SectionId, row => row.Row);
        return
        [
            new SectionView(null, null, bySection[null].ToList()),
            .. sections.Select(section => new SectionView(section.Id, section.Name, bySection[section.Id].ToList())),
        ];
    }

    private Expression<Func<TItem, SectionedRow>> SectionedRowOf<TItem>(TaskRowsSource<TItem> source, DateOnly today)
    {
        Expression<Func<TaskItem, TaskRow>> rowOf = task => new TaskRow(task.Id, task.Name, task.Status, db.Tasks.Count(subtask => subtask.ParentId == task.Id),
            task.Assignee == null ? null : new PersonSummary(task.Assignee.Id, task.Assignee.Name, task.Assignee.Email), task.Review != null,
            db.TasksToReassign.Any(left => left.Id == task.Id), task.DueDate, task.OriginalDueDate, task.ManualPushCount,
            task.ClosedAt == null && task.DueDate != null && task.DueDate < today);
        ParameterExpression item = source.Task.Parameters[0];
        Expression section = Expression.Invoke(source.SectionId, item);
        Expression row = Expression.Invoke(rowOf, source.Task.Body);
        return Expression.Lambda<Func<TItem, SectionedRow>>(Expression.New(typeof(SectionedRow).GetConstructor([typeof(long?), typeof(TaskRow)])!, section, row), item);
    }

    /// <summary>A task row and the id of the section it sits in.</summary>
    private sealed record SectionedRow(long? SectionId, TaskRow Row);
}
