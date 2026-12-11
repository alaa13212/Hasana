using Hasana.Domain.Visibility;

namespace Hasana.Application.Visibility;

/// <summary>The one answer to "can this person read this item", on the server only, never called over HTTP.</summary>
public interface IVisibility
{
    /// <summary>What <paramref name="personId" /> may read.</summary>
    Task<ReadScope> GetScopeAsync(long personId, CancellationToken cancellationToken);
}
