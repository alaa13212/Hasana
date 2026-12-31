using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the Expected deliverables of a task, who asks for its work and who may change them.</summary>
internal interface IExpectedDeliverables
{
    /// <summary>The Expected deliverables of <paramref name="task" />, which needs its project loaded.</summary>
    Task<ExpectedDeliverablesView> ReadAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>What the caller may not change the Expected deliverables of <paramref name="task" /> for, which needs its project loaded; null when they may.</summary>
    Task<Refusal?> FindBarAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The ids of the people who ask for the work of <paramref name="task" />, the leads and Dispatchers of its team not among them.</summary>
    Task<IReadOnlySet<long>> ReadAskingPersonIdsAsync(TaskItem task, CancellationToken cancellationToken);
}
