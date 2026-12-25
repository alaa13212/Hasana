using System.Linq.Expressions;

namespace Hasana.Infrastructure.Projects;

/// <summary>
///     Drops a person's standing entries in a project they may no longer read: their Project role, and their places as Required reviewer and as Follower in its Task templates.
///     The Project activity records a role and a Required reviewer that went. A deactivated person loses only the role.
/// </summary>
internal interface IStandingEntries
{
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
