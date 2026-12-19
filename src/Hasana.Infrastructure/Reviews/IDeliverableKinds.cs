using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the deliverable kinds a task offers.</summary>
internal interface IDeliverableKinds
{
    /// <summary>
    ///     The kinds turned on in the teams the task offers Review types of, and above them, by their team's name and their own; the pull
    ///     request kind only while the workspace has a GitHub App.
    /// </summary>
    Task<IReadOnlyList<DeliverableKind>> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The kind <paramref name="kindId" /> when the task offers it, refused when it offers none such.</summary>
    Task<DeliverableKind> RequireOfferedAsync(TaskItem task, long kindId, CancellationToken cancellationToken);
}
