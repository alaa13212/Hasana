using Hasana.Application.Appreciations;

namespace Hasana.Infrastructure.Appreciations;

/// <summary>Reads the Appreciations of tasks.</summary>
internal interface IGivenAppreciations
{
    /// <summary>The Appreciations of <paramref name="taskIds" />, which the caller may read, by task and in the order they were given.</summary>
    Task<ILookup<long, GivenAppreciation>> ReadAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);
}
