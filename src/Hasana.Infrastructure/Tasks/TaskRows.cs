using System.Linq.Expressions;
using Hasana.Application.Likes;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Likes;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskRows(HasanaDbContext db, IGivenLikes likes) : ITaskRows
{
    public async Task<List<SectionView>> ReadAsync<TItem>(TaskRowsSource<TItem> source, IReadOnlyList<TaskRowsSection> sections, CancellationToken cancellationToken) =>
        InSections(await ReadGroupedAsync(source, cancellationToken), sections.Select(section => new SectionHeading(section.Id, section.Name)));

    public Task<List<GroupedTaskRow>> ReadUnlikedAsync<TItem>(TaskRowsSource<TItem> source, CancellationToken cancellationToken)
    {
        IQueryable<TItem> readable = source.IsAllReadable ? source.Items : source.Items.WherePart(source.Task, source.Reader.Scope.Tasks);
        return readable.Select(GroupedRowOf(source)).ToListAsync(cancellationToken);
    }

    public async Task<List<SectionView>> LikeAsync(IReadOnlyList<GroupedTaskRow> rows, IReadOnlyList<SectionHeading> sections, CancellationToken cancellationToken) =>
        InSections((await WithLikesAsync(rows, cancellationToken)).ToLookup(row => row.GroupId, row => row.Row), sections);

    public async Task<ILookup<long?, TaskRow>> ReadGroupedAsync<TItem>(TaskRowsSource<TItem> source, CancellationToken cancellationToken)
    {
        if (!await source.Items.AnyAsync(cancellationToken))
            return Enumerable.Empty<GroupedTaskRow>().ToLookup(row => row.GroupId, row => row.Row);

        List<GroupedTaskRow> rows = await source.Items
            .WherePart(source.Task, source.Reader.Scope.Tasks)
            .Select(GroupedRowOf(source))
            .ToListAsync(cancellationToken);
        return (await WithLikesAsync(rows, cancellationToken)).ToLookup(row => row.GroupId, row => row.Row);
    }

    public async Task<List<GroupedTaskRow>> ReadPageAsync<TItem>(TaskRowsSource<TItem> source, TaskRowsWindow window, CancellationToken cancellationToken)
    {
        List<GroupedTaskRow> rows = await source.Items
            .WherePart(source.Task, source.Reader.Scope.Tasks)
            .Skip(window.Offset)
            .Take(window.Count)
            .Select(GroupedRowOf(source))
            .ToListAsync(cancellationToken);
        return await WithLikesAsync(rows, cancellationToken);
    }

    public async Task<List<TaskRow>> ReadRowsAsync(IQueryable<TaskItem> tasks, DateOnly today, CancellationToken cancellationToken)
    {
        List<TaskRow> rows = await tasks.Select(RowOf(today)).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, LikesView> given = await ReadLikesAsync(rows, cancellationToken);
        return rows.Select(row => row.Liked(given[row.Id])).ToList();
    }

    private static List<SectionView> InSections(ILookup<long?, TaskRow> bySection, IEnumerable<SectionHeading> sections) =>
    [
        SectionView.From(null, bySection[null].ToList()),
        .. sections.Select(section => SectionView.From(section, bySection[section.Id].ToList())),
    ];

    private async Task<List<GroupedTaskRow>> WithLikesAsync(IReadOnlyList<GroupedTaskRow> rows, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<long, LikesView> given = await ReadLikesAsync(rows.Select(row => row.Row), cancellationToken);
        return rows.Select(row => row.Liked(given[row.Row.Id])).ToList();
    }

    private Task<IReadOnlyDictionary<long, LikesView>> ReadLikesAsync(IEnumerable<TaskRow> rows, CancellationToken cancellationToken) =>
        likes.ReadOfTasksAsync(rows.Select(row => row.Id).Distinct().ToArray(), cancellationToken);

    private Expression<Func<TItem, GroupedTaskRow>> GroupedRowOf<TItem>(TaskRowsSource<TItem> source)
    {
        Expression<Func<TaskItem, TaskRow>> rowOf = RowOf(source.Reader.Today);
        ParameterExpression item = source.Task.Parameters[0];
        Expression group = Expression.Invoke(source.GroupId, item);
        Expression row = Expression.Invoke(rowOf, source.Task.Body);
        return Expression.Lambda<Func<TItem, GroupedTaskRow>>(Expression.Invoke(GroupedTaskRow.IN_GROUP, group, row), item);
    }

    private Expression<Func<TaskItem, TaskRow>> RowOf(DateOnly today) =>
        TaskRow.ReadWith(new TaskRowQueries(db.Tasks, db.TasksToReassign, db.IsLateOn(today), db.OpenDueDatePauses, db.Dependencies.Where(Dependency.IS_HOLDING), db.ExpectedDeliverables));
}
