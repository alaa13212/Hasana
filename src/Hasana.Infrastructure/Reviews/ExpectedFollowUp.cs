using Hasana.Domain.Activity;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Rules;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedFollowUp(IExpectedDeliverables expected, IActivityLog activity, INoticeProducer notices, IRuleTriggers rules, IChangeActor actor) : IExpectedFollowUp
{
    public async Task FollowAsync(TaskItem task, ReviewTransition transition, CancellationToken cancellationToken)
    {
        if (transition.Reviews.Work is not { } review)
            return;

        IReadOnlyList<ExpectedDeliverable> list = transition.Reviews.Expected;
        ExpectedProgress before = ProgressOf(list);
        Deliverable? approved = null;
        foreach (ExpectedDeliverable item in list.Where(item => item.IsFollowing))
        {
            ExpectedState stood = item.State;
            if (item.Deliverable is { } deliverable && review.Deliverables.Contains(deliverable))
                item.Follow();
            else
                item.Miss();

            if (item.State == stood)
                continue;

            if (item.State == ExpectedState.Delivered)
            {
                approved = item.Deliverable;
                activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableApproved, item.GoesBy));
            }
            else if (stood == ExpectedState.Delivered || item.State == ExpectedState.Missing)
                activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableMissing, item.GoesBy));
        }

        bool isCompletion = new StatusStep(transition.PreviousStatus, task.Status, task.IsMilestone).IsCompletion;
        long[] untoldIds = new[] { actor.PersonId, isCompletion ? task.RequesterId : null }.OfType<long>().ToArray();
        await SettleAsync(new ExpectedStep(task, before, ProgressOf(list)) { Arrival = approved is null ? null : new ExpectedArrival(approved.CurrentRound.AuthorId, untoldIds) }, cancellationToken);
    }

    public async Task SettleAsync(ExpectedStep step, CancellationToken cancellationToken)
    {
        if (!step.HasStoppedMissing)
            return;

        if (step.After.IsComplete)
            rules.NoteDelivered(step.Task.Id);

        if (step.Arrival is not { } arrival)
            return;

        IReadOnlySet<long> askingIds = await expected.ReadAskingPersonIdsAsync(step.Task, cancellationToken);
        await notices.ProduceExpectedHandedOverAsync(new LastHandedOver(step.Task, askingIds.Except(arrival.UntoldIds).ToHashSet(), arrival.ById), cancellationToken);
    }

    private static ExpectedProgress ProgressOf(IEnumerable<ExpectedDeliverable> list) => ExpectedProgress.Of(list.Select(item => item.State));
}
