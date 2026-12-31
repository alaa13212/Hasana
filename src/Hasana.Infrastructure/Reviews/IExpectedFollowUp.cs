using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What follows for the Expected deliverables of a task from a change to its reviews or to the list, within the open change.</summary>
internal interface IExpectedFollowUp
{
    /// <summary>Has the Expected deliverables of <paramref name="task" /> that stand as Deliverables follow what <paramref name="transition" /> made of their reviews, and settles that.</summary>
    Task FollowAsync(TaskItem task, ReviewTransition transition, CancellationToken cancellationToken);

    /// <summary>Settles <paramref name="step" />, the end of every change to where Expected deliverables stand: tells the asking side when what arrived left nothing missing, and sets off the Rules that wait for that once something is delivered.</summary>
    Task SettleAsync(ExpectedStep step, CancellationToken cancellationToken);
}
