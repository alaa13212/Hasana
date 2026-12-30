using Hasana.Domain.AccessRequests;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Visibility;

/// <summary>What the signed-in person may read.</summary>
public interface IVisibility
{
    /// <summary>The <see cref="ReadScope" /> of the signed-in person.</summary>
    Task<ReadScope> GetScopeAsync(CancellationToken cancellationToken);

    /// <summary>The <see cref="ReadScope" /> of the person with <paramref name="personId" />.</summary>
    Task<ReadScope> GetScopeOfAsync(long personId, CancellationToken cancellationToken);

    /// <summary>The <see cref="ReadScope" /> of an Actor that is no person, of <paramref name="standing" /> and with the tasks with <paramref name="heldTaskIds" /> in its hands.</summary>
    Task<ReadScope> GetScopeOfAsync(WorkspaceStanding standing, IReadOnlyCollection<long> heldTaskIds, CancellationToken cancellationToken);

    /// <summary>The <see cref="ReadScope" /> of each person of <paramref name="personIds" />.</summary>
    Task<IReadOnlyList<ReadScope>> GetScopesOfAsync(IReadOnlyCollection<long> personIds, CancellationToken cancellationToken);

    /// <summary>Those of <paramref name="items" /> that exist and that the reader with <paramref name="scope" /> may read.</summary>
    Task<IReadOnlySet<AccessItem>> ReadableAmongAsync(ReadScope scope, IReadOnlyCollection<AccessItem> items, CancellationToken cancellationToken);
}
