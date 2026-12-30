using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Capacity;

/// <summary>Weekly capacity: the Organisation default per measure and each member's override. Any signed-in person reads.</summary>
[RemoteService]
public interface IWeeklyCapacityService
{
    /// <summary>The Organisation default of every measure, task count first and then each Number and Duration custom field name; no override applies.</summary>
    [Authorize]
    Task<IReadOnlyList<WeeklyCapacityLine>> GetDefaultsAsync(CancellationToken cancellationToken);

    /// <summary>The Weekly capacity of every active member of the workspace.</summary>
    [Authorize]
    Task<IReadOnlyList<MemberWeeklyCapacities>> GetForWorkspaceAsync(CancellationToken cancellationToken);

    /// <summary>The Weekly capacity of every active member of the team with <paramref name="teamId" />.</summary>
    [Authorize]
    Task<IReadOnlyList<MemberWeeklyCapacities>> GetForTeamAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets or, with no value, removes the Organisation default of a measure and lists the change in the change list; refuses with
    ///     <see cref="Refusal.NotWorkspaceAdmin" />, <see cref="Refusal.UnknownWeeklyCapacityMeasure" /> and <see cref="Refusal.InvalidWeeklyCapacity" />.
    /// </summary>
    [Authorize]
    Task SetDefaultAsync(DefaultWeeklyCapacityForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets or, with no value, removes an active member's override of a measure, for a workspace admin or a lead of a team the member
    ///     is in; refuses with <see cref="Refusal.WeeklyCapacityChangeNotAllowed" />, <see cref="Refusal.PersonDeactivated" /> and the default's refusals.
    /// </summary>
    [Authorize]
    Task SetOverrideAsync(MemberWeeklyCapacityForm form, CancellationToken cancellationToken);
}
