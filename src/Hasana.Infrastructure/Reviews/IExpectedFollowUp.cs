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

    /// <summary>Tells the Requester of <paramref name="task" />, whose reviews stand as <paramref name="reviews" /> says, that it was completed, and the rest of the asking side when Expected deliverables were missing; of a Milestone with none missing, nobody.</summary>
    Task TellCompletedAsync(TaskItem task, TaskReviewState reviews, CancellationToken cancellationToken);

    /// <summary>Does as <see cref="TellCompletedAsync(TaskItem, TaskReviewState, CancellationToken)" /> for the task of each of <paramref name="completions" />, as saved, in the same queries however many there are.</summary>
    Task TellCompletedAsync(IReadOnlyCollection<TaskCompletion> completions, CancellationToken cancellationToken);
}
