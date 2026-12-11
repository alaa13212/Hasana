using Hasana.Domain.Visibility;

namespace Hasana.Application.Visibility;

/// <summary>What the signed-in person may read.</summary>
public interface IVisibility
{
    /// <summary>The <see cref="ReadScope" /> of the signed-in person.</summary>
    Task<ReadScope> GetScopeAsync(CancellationToken cancellationToken);
}
