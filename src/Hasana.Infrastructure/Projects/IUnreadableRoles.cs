using System.Linq.Expressions;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Drops the Project roles of people who may no longer read their project.</summary>
internal interface IUnreadableRoles
{
    /// <summary>
    ///     Within the open change, removes each role among those satisfying <paramref name="among" /> whose person may no longer read its
    ///     project, and records it; the change saves it.
    /// </summary>
    Task DropAsync(Expression<Func<ProjectRole, bool>> among, CancellationToken cancellationToken);
}
