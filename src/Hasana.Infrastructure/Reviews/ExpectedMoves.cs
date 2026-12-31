using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedMoves(HasanaDbContext db, IExpectedDeliverables expected, ITaskReviews reviews, IReviewFollowUp reviewFollowUp, IExpectedFollowUp followUp, IActivityLog activity, INoticeProducer notices, IChangeActor actor, TimeProvider clock) : IExpectedMoves
{
    public async Task<ExpectedDeliverable> RequireMissingAsync(TaskItem task, long id, CancellationToken cancellationToken)
    {
        ExpectedDeliverable item = await expected.FindAsync(task.Id, id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownExpectedDeliverable);
        item.CheckHandOver(await expected.ReadViewerAsync(task, canChangeTask: true, cancellationToken))?.ToRefusal().Throw();
        return item;
    }

    public Task AddAsync(IReadOnlyList<ExpectedDeliverable> items, CancellationToken cancellationToken) =>
        items.Count == 0 ? Task.CompletedTask : ChangeListAsync(items, new Move(ActivityKind.ExpectedDeliverableAdded, _ => { }), cancellationToken);

    public Task ChangeAsync(ExpectedDeliverable item, CancellationToken cancellationToken) =>
        ChangeListAsync([item], new Move(ActivityKind.ExpectedDeliverableChanged, moved => moved.LeaveUnsuited()), cancellationToken);

    public Task HandOverAsync(ExpectedDeliverable item, HandedWork work, CancellationToken cancellationToken)
    {
        RequireCarried(item, work);
        ActivityKind? kind = work.Deliverable is { ApprovedRound: null } ? null : ActivityKind.ExpectedDeliverableHandedOver;
        return MoveAsync([item], new Move(kind, moved =>
        {
            if (work.Attachment is { } attachment)
                moved.HandOver(attachment);
            else if (work.Deliverable is { } deliverable)
                moved.HandOver(deliverable);
            else
                moved.HandOver();
        }), cancellationToken);
    }

    public Task TakeBackAsync(ExpectedDeliverable item, CancellationToken cancellationToken) => TakeBackAsync([item], cancellationToken);

    public async Task TakeBackAsync(Attachment deleted, CancellationToken cancellationToken)
    {
        long? roundId = deleted.ReviewRoundId;
        List<ExpectedDeliverable> items = await db.ExpectedDeliverables.Include(item => item.Kind).Include(item => item.Task.Project)
            .Where(item => item.AttachmentId == deleted.Id
                           || (roundId != null && item.Kind!.Carries == DeliverableCarries.File
                                               && item.Deliverable!.Rounds.Any(round => round.Id == roundId && round.Attachments.All(attachment => attachment.Id == deleted.Id))))
            .ToListAsync(cancellationToken);
        items.RemoveAll(item => item.State != ExpectedState.Delivered);
        if (items.Count == 0)
            return;

        ExpectedDeliverable.CheckLoseWork(items[0].Task)?.ToRefusal().Throw();
        await TakeBackAsync(items, cancellationToken);
    }

    public async Task MarkNotNeededAsync(ExpectedDeliverable item, string reason, CancellationToken cancellationToken)
    {
        long personId = actor.RequirePersonId();
        IReadOnlySet<long> askingIds = await expected.ReadAskingPersonIdsAsync(item.Task, cancellationToken);
        await MoveAsync([item], new Move(ActivityKind.ExpectedDeliverableNotNeeded, moved => moved.MarkNotNeeded(reason, personId), reason), cancellationToken);
        await notices.ProduceExpectedNotNeededAsync(item, askingIds, cancellationToken);
    }

    public Task PutBackAsync(ExpectedDeliverable item, CancellationToken cancellationToken) => ChangeListAsync([item], new Move(ActivityKind.ExpectedDeliverablePutBack, moved => moved.Follow()), cancellationToken);

    public Task RemoveAsync(ExpectedDeliverable item, CancellationToken cancellationToken) =>
        ChangeListAsync([item], new Move(ActivityKind.ExpectedDeliverableRemoved, moved => db.ExpectedDeliverables.Remove(moved)), cancellationToken);

    /// <summary>Refuses unless the kind of <paramref name="item" /> carries <paramref name="work" />.</summary>
    private static void RequireCarried(ExpectedDeliverable item, HandedWork work)
    {
        if (work.Attachment is { } attachment)
        {
            if (item.Kind is not { } kind)
                throw new RefusedException(Refusal.DeliverableKindCarriesOther);

            kind.Carried.CheckHandedOver(attachment.Url)?.ToRefusal().Throw();
        }
        else if (work.Deliverable is { } deliverable)
        {
            if (OfferedWork.Of(deliverable) is not { } offered || !offered.Fills(item.Kind?.Carried, item.NamedApprover is not null))
                throw new RefusedException(Refusal.UnknownDeliverable);
        }
        else if (item.Kind is not null)
            throw new RefusedException(Refusal.UnknownAttachment);
    }

    private Task TakeBackAsync(IReadOnlyList<ExpectedDeliverable> items, CancellationToken cancellationToken) =>
        MoveAsync(items, new Move(ActivityKind.ExpectedDeliverableTakenBack, moved => moved.Miss()), cancellationToken);

    /// <summary>Makes <paramref name="move" /> of <paramref name="items" />, one or more of one task, and tells the assignee once that their list changed, unless it returned the task to somebody else.</summary>
    private async Task ChangeListAsync(IReadOnlyList<ExpectedDeliverable> items, Move move, CancellationToken cancellationToken)
    {
        TaskItem task = items[0].Task;
        long? assigneeId = task.AssigneeId;
        await MoveAsync(items, move, cancellationToken);
        if (task.AssigneeId == assigneeId)
            await notices.ProduceExpectedChangedAsync(task, cancellationToken);
    }

    /// <summary>
    ///     Makes <paramref name="move" /> of <paramref name="items" />, one or more of one task, and records it, has the review of the task do without the Deliverables they let go
    ///     of, and settles it all.
    /// </summary>
    private async Task MoveAsync(IReadOnlyList<ExpectedDeliverable> items, Move move, CancellationToken cancellationToken)
    {
        TaskItem task = items[0].Task;
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        ExpectedProgress progress = ExpectedProgress.Of(state.Expected.Select(item => item.State));
        ExpectedChange change = ExpectedChange.Of(state, items);
        foreach (ExpectedDeliverable item in items)
        {
            ExpectedState stood = item.State;
            move.Make(item);
            if (move.Kind is { } kind)
                activity.Record(task, ActivityChange.OfExpected(kind, item.GoesBy) with { Reason = move.Reason });

            if (move.Kind == ActivityKind.ExpectedDeliverableChanged && stood != item.State)
                activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableMissing, item.GoesBy));
        }

        state = state with { Expected = state.Expected.Union(items).Where(item => db.Entry(item).State != EntityState.Deleted).ToList() };
        ExpectedProgress moved = ExpectedProgress.Of(state.Expected.Select(item => item.State));
        ReviewTransition transition = new ReviewedTask(task, state).ChangeExpected(change, clock.GetUtcNow());
        ExpectedArrival? arrival = move.Kind == ActivityKind.ExpectedDeliverableHandedOver
            ? new ExpectedArrival(actor.RequireMaker().PersonId, transition.IdsToldOtherwise(task, await db.ReadReceiverIdsAsync(transition.Return, cancellationToken)))
            : null;
        await followUp.SettleAsync(new ExpectedStep(task, progress, moved) { Arrival = arrival }, cancellationToken);
        await reviewFollowUp.ApplyAsync(task, transition, cancellationToken);
    }

    /// <summary>A change to where an Expected deliverable stands: the entry that records it, null for none, what makes it, and the reason given, null for none.</summary>
    private readonly record struct Move(ActivityKind? Kind, Action<ExpectedDeliverable> Make, string? Reason = null);
}
