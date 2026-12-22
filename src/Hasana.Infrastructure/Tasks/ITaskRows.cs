using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads task rows for the caller, as every task list shows them.</summary>
internal interface ITaskRows
{
    /// <summary>The tasks of <paramref name="source" /> the caller may read, in their order, as rows grouped by <paramref name="sections" />, those in no section first.</summary>
    Task<List<SectionView>> ReadAsync<TItem>(TaskRowsSource<TItem> source, IReadOnlyList<TaskRowsSection> sections, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync{TItem}" /> but by the id of the section each row sits in, sections with no row left out.</summary>
    Task<ILookup<long?, TaskRow>> ReadBySectionAsync<TItem>(TaskRowsSource<TItem> source, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync{TItem}" /> but flat: the rows of <paramref name="window" /> among the readable ones, each with its section's id, cut by the database.</summary>
    Task<List<SectionedTaskRow>> ReadPageAsync<TItem>(TaskRowsSource<TItem> source, TaskRowsWindow window, CancellationToken cancellationToken);

    /// <summary>The rows of <paramref name="tasks" />, in no set order, read on the working day <paramref name="today" />.</summary>
    Task<List<TaskRow>> ReadRowsAsync(IQueryable<TaskItem> tasks, DateOnly today, CancellationToken cancellationToken);
}
