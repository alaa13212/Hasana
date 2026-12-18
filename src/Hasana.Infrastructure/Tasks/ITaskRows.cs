using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads task rows for the caller, as every task list shows them.</summary>
internal interface ITaskRows
{
    /// <summary>The tasks of <paramref name="source" /> the caller may read, in their order, as rows grouped by <paramref name="sections" />, those in no section first.</summary>
    Task<List<SectionView>> ReadAsync<TItem>(TaskRowsSource<TItem> source, IReadOnlyList<TaskRowsSection> sections, CancellationToken cancellationToken);

    /// <summary>The rows of <paramref name="tasks" />, in no set order, read on the working day <paramref name="today" />.</summary>
    Task<List<TaskRow>> ReadRowsAsync(IQueryable<TaskItem> tasks, DateOnly today, CancellationToken cancellationToken);
}
