using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the deliverable kinds a task offers and decides whether a deliverable may be asked as one.</summary>
internal interface IDeliverableKinds
{
    /// <summary>
    ///     The kinds turned on in the teams the task offers Review types of, and above them, by their team's name and their own; the pull
    ///     request kind only while the workspace has a GitHub App.
    /// </summary>
    Task<IReadOnlyList<DeliverableKind>> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The kind <paramref name="kindId" /> when the task offers it, refused when it offers none such.</summary>
    Task<DeliverableKind> RequireOfferedAsync(TaskItem task, long kindId, CancellationToken cancellationToken);

    /// <summary>
    ///     The kind each form of <paramref name="forms" /> that names one asks its deliverable as, each offered by the task and carrying what
    ///     its form gives; refused when a form without a kind gives a link or pull request address.
    /// </summary>
    Task<IReadOnlyDictionary<DeliverableForm, DeliverableKind>> RequireAskedAsync(TaskItem task, IEnumerable<DeliverableForm> forms, CancellationToken cancellationToken);

    /// <summary>Refuses a <paramref name="link" /> that the kind of <paramref name="deliverable" /> does not take.</summary>
    void RequireLinkFits(Deliverable deliverable, string link);
}
