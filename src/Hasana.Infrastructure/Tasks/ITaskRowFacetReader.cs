using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Reads the Tags and Custom field values that lists show of their tasks.</summary>
internal interface ITaskRowFacetReader
{
    /// <summary>The Tags of each of the tasks with <paramref name="taskIds" /> that a project the reader with <paramref name="scope" /> may read lists with the task or one above it, ordered by name; tasks without any are left out.</summary>
    Task<IReadOnlyDictionary<long, IReadOnlyList<TagSummary>>> ReadTagsAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>The <paramref name="sections" />, their tasks with the Tags the caller sees and their values for the fields with <paramref name="fieldIds" />, which the caller has to be allowed to see on them.</summary>
    Task<List<SectionView>> AddToAsync(IReadOnlyList<SectionView> sections, IReadOnlyCollection<long> fieldIds, CancellationToken cancellationToken);
}
