using Hasana.Domain.Visibility;

namespace Hasana.Application.Visibility;

/// <summary>What the signed-in person may read; on the server only, never called over HTTP.</summary>
public interface IVisibility
{
    /// <summary>The <see cref="ReadScope" /> of the signed-in person.</summary>
    Task<ReadScope> GetScopeAsync(CancellationToken cancellationToken);
}
