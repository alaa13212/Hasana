using Hasana.Application.Sections;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads task rows for the caller, as every task list shows them.</summary>
internal interface ITaskRows
{
    /// <summary>The tasks of <paramref name="source" /> the caller may read, in their order, as rows grouped by <paramref name="sections" />, those in no section first.</summary>
    Task<List<SectionView>> ReadAsync<TItem>(TaskRowsSource<TItem> source, IReadOnlyList<TaskRowsSection> sections, CancellationToken cancellationToken);
}
