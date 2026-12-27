using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.AccessRequests;

/// <summary>
///     Access requests: a reader asks to read a project, portfolio or goal they may not read, and the owning team's own lead and Dispatchers, or the leads of the
///     nearest team above while it has no lead, answer it once; the workspace admins answer for an Organisation goal. A request closes by itself the moment the requester may read the item another way, the item is deleted or the requester is deactivated.
/// </summary>
[RemoteService]
public interface IAccessRequestService
{
    /// <summary>
    ///     The items a portfolio lists that the caller may not read, in the order they were added, each named only by its kind and owning team;
    ///     refuses with <see cref="Refusal.UnknownPortfolio" />.
    /// </summary>
    Task<IReadOnlyList<HiddenItemRow>> GetHiddenItemsAsync(long portfolioId, CancellationToken cancellationToken);

    /// <summary>As <see cref="GetHiddenItemsAsync" />, for the items connected to a goal; refuses with <see cref="Refusal.UnknownGoal" />.</summary>
    Task<IReadOnlyList<HiddenItemRow>> GetHiddenGoalItemsAsync(long goalId, CancellationToken cancellationToken);

    /// <summary>
    ///     Asks for access to an item the caller may not read, telling those who answer in Team intake; refuses with <see cref="Refusal.UnknownProject" />,
    ///     <see cref="Refusal.UnknownPortfolio" /> or <see cref="Refusal.UnknownGoal" /> alike when it does not exist or no portfolio or goal the caller may read lists it, with <see cref="Refusal.AccessNotNeeded" /> when the
    ///     caller may read it, with <see cref="Refusal.AccessRequestAlreadyOpen" /> while the caller's earlier request for it is open, and with <see cref="Refusal.PersonDeactivated" /> once the caller is deactivated.
    /// </summary>
    Task RequestAsync(AccessRequestForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Grants an open request, adding the requester as a Project member, Portfolio member or Goal member, and tells the requester in Activity; refuses with
    ///     <see cref="Refusal.UnknownAccessRequest" /> unless the caller is asked to answer it, with <see cref="Refusal.AccessRequestClosed" /> once it is answered or closed, and with <see cref="Refusal.PersonDeactivated" /> when the requester is deactivated.
    /// </summary>
    Task GrantAsync(long requestId, CancellationToken cancellationToken);

    /// <summary>Declines an open request with an optional reason and tells the requester in Activity, under the same rules as <see cref="GrantAsync" />, but whether or not the requester is deactivated.</summary>
    Task DeclineAsync(AccessDeclineForm form, CancellationToken cancellationToken);
}
