using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads task rows for the caller, as every task list shows them.</summary>
internal interface ITaskRows
{
    /// <summary>The tasks of <paramref name="source" /> the caller may read, in their order, as rows grouped by <paramref name="sections" />, those in no section first.</summary>
    Task<List<SectionView>> ReadAsync<TItem>(TaskRowsSource<TItem> source, IReadOnlyList<TaskRowsSection> sections, CancellationToken cancellationToken);

    /// <summary>The tasks of <paramref name="source" /> the caller may read, in their order, as rows by the id of their group, null for those in none; groups with no row are left out.</summary>
    Task<ILookup<long?, TaskRow>> ReadGroupedAsync<TItem>(TaskRowsSource<TItem> source, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadGroupedAsync{TItem}" /> but flat and without their Likes, which show each reader their own.</summary>
    Task<List<GroupedTaskRow>> ReadUnlikedAsync<TItem>(TaskRowsSource<TItem> source, CancellationToken cancellationToken);

    /// <summary>The <paramref name="rows" />, read without their Likes, with those the caller sees, grouped by <paramref name="sections" />, those in no section first.</summary>
    Task<List<SectionView>> LikeAsync(IReadOnlyList<GroupedTaskRow> rows, IReadOnlyList<SectionHeading> sections, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync{TItem}" /> but flat: the rows of <paramref name="window" /> among the readable ones, each with its group's id, cut by the database.</summary>
    Task<List<GroupedTaskRow>> ReadPageAsync<TItem>(TaskRowsSource<TItem> source, TaskRowsWindow window, CancellationToken cancellationToken);

    /// <summary>The rows of <paramref name="tasks" />, in no set order, read on the working day <paramref name="today" />.</summary>
    Task<List<TaskRow>> ReadRowsAsync(IQueryable<TaskItem> tasks, DateOnly today, CancellationToken cancellationToken);
}
