using System.Linq.Expressions;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>
///     Finds and drops a person's standing entries in a project they may no longer read: their Project role, and their places as Required reviewer and as Follower in its Task templates.
///     The Project activity records a role and a Required reviewer that went. A deactivated person loses only the role. A Follower is dropped without being found first.
/// </summary>
internal interface IStandingEntries
{
    /// <summary>Who has a Project role or is a Required reviewer in <paramref name="project" /> and could not read it if its team and Visibility were as given, ordered by name.</summary>
    Task<IReadOnlyList<StandingLoss>> ReadLossesAsync(Project project, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadLossesAsync" />, within the open change, holding everyone the project names and the team tree until the change ends.</summary>
    Task<IReadOnlyList<StandingLoss>> HoldLossesAsync(Project project, CancellationToken cancellationToken);

    /// <summary>
    ///     Within the open change, drops the entries among those satisfying <paramref name="among" /> whose person may not read the project, all of whom could before the change; the change saves it.
    ///     Holds those people and the team tree until the change ends.
    /// </summary>
    Task DropUnreadableAsync(Expression<Func<StandingEntry, bool>> among, CancellationToken cancellationToken);

    /// <summary>
    ///     While a save is made, drops the entries among those satisfying <paramref name="among" /> whose person that save stops from reading the project. A Required reviewer or Follower who could not
    ///     read it before stays.
    /// </summary>
    Task DropLostAsync(Expression<Func<StandingEntry, bool>> among, CancellationToken cancellationToken);
}
