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

    public async Task AddAsync(IReadOnlyList<ExpectedDeliverable> items, CancellationToken cancellationToken)
    {
        if (items.Count == 0)
            return;

        await MoveAsync(items, new Move(ActivityKind.ExpectedDeliverableAdded, _ => { }), cancellationToken);
        await notices.ProduceExpectedChangedAsync(items[0].Task, cancellationToken);
    }

    public async Task ChangeAsync(ExpectedDeliverable item, CancellationToken cancellationToken)
    {
        await MoveAsync([item], new Move(ActivityKind.ExpectedDeliverableChanged, moved => moved.LeaveUnsuited()), cancellationToken);
        await notices.ProduceExpectedChangedAsync(item.Task, cancellationToken);
    }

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
        await MoveAsync([item], new Move(ActivityKind.ExpectedDeliverableNotNeeded, moved => moved.MarkNotNeeded(reason, personId), reason), cancellationToken);
        await notices.ProduceExpectedNotNeededAsync(item, await expected.ReadAskingPersonIdsAsync(item.Task, cancellationToken), cancellationToken);
    }

    public async Task PutBackAsync(ExpectedDeliverable item, CancellationToken cancellationToken)
    {
        await MoveAsync([item], new Move(ActivityKind.ExpectedDeliverablePutBack, moved => moved.Follow()), cancellationToken);
        await notices.ProduceExpectedChangedAsync(item.Task, cancellationToken);
    }

    public async Task RemoveAsync(ExpectedDeliverable item, CancellationToken cancellationToken)
    {
        await MoveAsync([item], new Move(ActivityKind.ExpectedDeliverableRemoved, moved => db.ExpectedDeliverables.Remove(moved)), cancellationToken);
        await notices.ProduceExpectedChangedAsync(item.Task, cancellationToken);
    }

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

    /// <summary>
    ///     Makes <paramref name="move" /> of <paramref name="items" />, one or more of one task, and records it, has the review of the task do without the Deliverables they let go
    ///     of, and settles it all.
    /// </summary>
    private async Task MoveAsync(IReadOnlyList<ExpectedDeliverable> items, Move move, CancellationToken cancellationToken)
    {
        TaskItem task = items[0].Task;
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        ExpectedProgress progress = ExpectedProgress.Of(state.Expected.Select(item => item.State));
        List<ExpectedStanding> before = items.Select(ExpectedStanding.Of).ToList();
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
        await reviewFollowUp.ApplyAsync(task, new ReviewedTask(task, state).ChangeExpected(before, clock.GetUtcNow()), cancellationToken);
        await followUp.SettleAsync(new ExpectedStep(task, progress, moved) { Arrival = move.Kind == ActivityKind.ExpectedDeliverableHandedOver ? new ExpectedArrival(actor.RequireMaker().PersonId, []) : null }, cancellationToken);
    }

    /// <summary>A change to where an Expected deliverable stands: the entry that records it, null for none, what makes it, and the reason given, null for none.</summary>
    private readonly record struct Move(ActivityKind? Kind, Action<ExpectedDeliverable> Make, string? Reason = null);
}
