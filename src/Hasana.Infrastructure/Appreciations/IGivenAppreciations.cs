using Hasana.Application.Appreciations;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Appreciations;

/// <summary>Reads the Appreciations of tasks.</summary>
internal interface IGivenAppreciations
{
    /// <summary>The Appreciations of <paramref name="task" /> as the person with <paramref name="readerId" />, who may read it, sees them.</summary>
    Task<AppreciationsView> ReadViewAsync(TaskItem task, long readerId, CancellationToken cancellationToken);

    /// <summary>The Appreciations of <paramref name="taskIds" />, which the caller may read, by task and in the order they were given.</summary>
    Task<ILookup<long, GivenAppreciation>> ReadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
