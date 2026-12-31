using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Rules;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedFollowUp(HasanaDbContext db, IExpectedDeliverables expected, IActivityLog activity, INoticeProducer notices, IRuleTriggers rules, IChangeActor actor) : IExpectedFollowUp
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

        ExpectedArrival? arrival = null;
        if (approved is not null)
        {
            IReadOnlyCollection<long> toldOtherwiseIds = transition.IdsToldOtherwise(task, await db.ReadReceiverIdsAsync(transition.Return, cancellationToken));
            arrival = new ExpectedArrival(Maker.Of(approved.CurrentRound.AuthorId, approved.CurrentRound.IsByAgent), actor.PersonId is { } actorId ? [.. toldOtherwiseIds, actorId] : toldOtherwiseIds);
        }

        await SettleAsync(new ExpectedStep(task, before, ProgressOf(list)) { Arrival = arrival }, cancellationToken);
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
        await notices.ProduceExpectedHandedOverAsync(new LastHandedOver(step.Task, askingIds.Except(arrival.UntoldIds).ToHashSet(), arrival.By), cancellationToken);
    }

    public Task TellCompletedAsync(TaskItem task, TaskReviewState reviews, CancellationToken cancellationToken) =>
        TellCompletedAsync([new TaskCompletion(task, task.IsMilestone)], reviews.Missing.ToLookup(item => item.TaskId, item => item.GoesBy), cancellationToken);

    public async Task TellCompletedAsync(IReadOnlyCollection<TaskCompletion> completions, CancellationToken cancellationToken) =>
        await TellCompletedAsync(completions, await expected.ReadMissingAsync(completions.Select(completion => completion.Task.Id).ToArray(), cancellationToken), cancellationToken);

    private async Task TellCompletedAsync(IReadOnlyCollection<TaskCompletion> completions, ILookup<long, ExpectedDeliverableName> missing, CancellationToken cancellationToken)
    {
        List<TaskItem> tasks = completions.Where(completion => !completion.IsMilestone || missing.Contains(completion.Task.Id)).Select(completion => completion.Task).ToList();
        IReadOnlyDictionary<long, IReadOnlySet<long>> askingIds = await expected.ReadAskingPersonIdsAsync(tasks.Where(task => missing.Contains(task.Id)).ToList(), cancellationToken);
        await notices.ProduceCompletedAsync(tasks.Select(task => new CompletedTask(task, missing[task.Id].ToList(), askingIds.GetValueOrDefault(task.Id, new HashSet<long>()))).ToList(), cancellationToken);
    }

    private static ExpectedProgress ProgressOf(IEnumerable<ExpectedDeliverable> list) => ExpectedProgress.Of(list.Select(item => item.State));
}
