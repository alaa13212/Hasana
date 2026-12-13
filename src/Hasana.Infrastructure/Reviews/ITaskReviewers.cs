using Hasana.Application.People;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Says who may give a verdict or a decision on a task.</summary>
internal interface ITaskReviewers
{
    /// <summary>The active people who may review or decide on <paramref name="task" />, which needs its project loaded, by name.</summary>
    Task<IReadOnlyList<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken);
}
