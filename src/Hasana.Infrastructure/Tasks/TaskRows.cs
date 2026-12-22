using System.Linq.Expressions;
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
        ILookup<long?, TaskRow> bySection = await ReadBySectionAsync(source, cancellationToken);
        return
        [
            SectionView.From(null, bySection[null].ToList()),
            .. sections.Select(section => SectionView.From(new SectionHeading(section.Id, section.Name), bySection[section.Id].ToList())),
        ];
    }

    public async Task<ILookup<long?, TaskRow>> ReadBySectionAsync<TItem>(TaskRowsSource<TItem> source, CancellationToken cancellationToken)
    {
        List<SectionedTaskRow> rows = await source.Items
            .WherePart(source.Task, source.Reader.Scope.Tasks)
            .Select(SectionedRowOf(source))
            .ToListAsync(cancellationToken);
        return rows.ToLookup(row => row.SectionId, row => row.Row);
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
        ParameterExpression item = source.Task.Parameters[0];
        Expression section = Expression.Invoke(source.SectionId, item);
        Expression row = Expression.Invoke(rowOf, source.Task.Body);
        return Expression.Lambda<Func<TItem, SectionedTaskRow>>(Expression.Invoke(SectionedTaskRow.IN_SECTION, section, row), item);
    }

    private Expression<Func<TaskItem, TaskRow>> RowOf(DateOnly today) =>
        TaskRow.ReadWith(new TaskRowQueries(db.Tasks, db.TasksToReassign, db.TasksLateOn(today), db.OpenDueDatePauses, db.Dependencies.Where(Dependency.IS_HOLDING)));
}
