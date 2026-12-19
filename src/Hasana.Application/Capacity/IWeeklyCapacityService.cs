using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authorization;

namespace Hasana.Application.Capacity;

/// <summary>
///     Weekly capacity: the Organisation default per measure and each member's override. Any signed-in person reads;
///     changes are never listed, noticed or offered to agents.
/// </summary>
[RemoteService]
public interface IWeeklyCapacityService
{
    /// <summary>The Organisation default of every measure, task count first and then each Number custom field name; no override applies.</summary>
    [Authorize]
    Task<IReadOnlyList<CapacityLine>> GetDefaultsAsync(CancellationToken cancellationToken);

    /// <summary>The Weekly capacity of each of the given people; people who do not exist are left out.</summary>
    [Authorize]
    Task<IReadOnlyList<MemberCapacities>> GetForPeopleAsync(IReadOnlyList<long> personIds, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets or, with no value, removes the Organisation default of a measure; refuses with
    ///     <see cref="Refusal.NotWorkspaceAdmin" />, <see cref="Refusal.UnknownCapacityMeasure" /> and <see cref="Refusal.InvalidWeeklyCapacity" />.
    /// </summary>
    [Authorize]
    Task SetDefaultAsync(DefaultCapacityForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets or, with no value, removes a member's override of a measure; a workspace admin or a lead of any team the
    ///     member is in may, anyone else is refused with <see cref="Refusal.CapacityChangeNotAllowed" />, and
    ///     <see cref="Refusal.UnknownPerson" />, <see cref="Refusal.UnknownCapacityMeasure" /> and <see cref="Refusal.InvalidWeeklyCapacity" /> refuse too.
    /// </summary>
    [Authorize]
    Task SetOverrideAsync(MemberCapacityForm form, CancellationToken cancellationToken);
}
