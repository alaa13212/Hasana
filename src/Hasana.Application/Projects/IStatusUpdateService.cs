using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.RemoteService;

namespace Hasana.Application.Projects;

/// <summary>
///     The Status updates of projects: whoever may read a project reads them, and whoever works on its owning team's projects posts,
///     edits and deletes them.
/// </summary>
[RemoteService]
public interface IStatusUpdateService
{
    /// <summary>A project's Status updates; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<StatusUpdateList> GetStatusUpdatesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>One Status update in full; refuses with <see cref="Refusal.UnknownStatusUpdate" />.</summary>
    Task<StatusUpdateView> GetStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken);

    /// <summary>The progress an update posted now would freeze; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<ProgressSnapshot> GetProgressAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Posts an update and returns its id, telling those it mentions. A Complete update completes an open project, and any other reopens a completed one, also one completed in Asana. Refuses with <see cref="Refusal.UnknownProject" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" /> and <see cref="Refusal.StatusUpdateNeedsDeliveryProject" />.
    /// </summary>
    Task<long> PostAsync(NewStatusUpdateForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Changes what an update says, keeping its progress and posting date and marking it Edited, telling those it newly mentions; a project completed in
    ///     Hasana whose latest update is no longer a Complete one reopens, and one completed in Asana stays completed. Refuses with <see cref="Refusal.UnknownStatusUpdate" />, <see cref="Refusal.ProjectChangeNotAllowed" />, and
    ///     with <see cref="Refusal.StatusUpdateChanged" /> when it no longer says what the form says the caller saw.
    /// </summary>
    Task EditAsync(StatusUpdateEditForm form, CancellationToken cancellationToken);

    /// <summary>A project's Status cadence; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<StatusCadenceView> GetCadenceAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Sets how often a Delivery project owes an update, its current period then owing nothing. Refuses with <see cref="Refusal.UnknownProject" />,
    ///     <see cref="Refusal.ProjectChangeNotAllowed" /> and <see cref="Refusal.StatusUpdateNeedsDeliveryProject" />.
    /// </summary>
    Task SetCadenceAsync(StatusCadenceForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Deletes an update for good, reopening a project completed in Hasana whose latest update is then no longer a Complete one, while one completed in Asana stays completed; refuses with <see cref="Refusal.UnknownStatusUpdate" /> and <see cref="Refusal.ProjectChangeNotAllowed" />.
    /// </summary>
    Task DeleteAsync(long statusUpdateId, CancellationToken cancellationToken);
}
