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

internal sealed class ExpectedMoves(HasanaDbContext db, IExpectedDeliverables expected, ITaskReviews reviews, IActivityLog activity, INoticeProducer notices, IChangeActor actor) : IExpectedMoves
{
    public async Task<ExpectedDeliverable> RequireMissingAsync(TaskItem task, long id, CancellationToken cancellationToken)
    {
        ExpectedDeliverable item = await expected.FindAsync(task.Id, id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownExpectedDeliverable);
        item.CheckHandOver(await expected.ReadViewerAsync(task, canChangeTask: true, cancellationToken))?.ToRefusal().Throw();
        return item;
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
            {
                moved.Become(deliverable);
                moved.Follow();
            }
            else
                moved.HandOver();
        }), cancellationToken);
    }

    public async Task FollowAsync(TaskItem task, ReviewTransition transition, CancellationToken cancellationToken)
    {
        if (transition.Reviews.Work is not { } review)
            return;

        List<ExpectedDeliverable> list = await db.ExpectedDeliverables.Include(item => item.Kind).Where(item => item.TaskId == task.Id).ToListAsync(cancellationToken);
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

        if (approved is null || before.HasNothingMissing || !ProgressOf(list).HasNothingMissing)
            return;

        HashSet<long> toldIds = [.. await expected.ReadAskingPersonIdsAsync(task, cancellationToken)];
        toldIds.RemoveWhere(personId => personId == actor.PersonId);
        if (new StatusStep(transition.PreviousStatus, task.Status, task.IsMilestone).IsCompletion && task.RequesterId is { } requesterId)
            toldIds.Remove(requesterId);

        await notices.ProduceExpectedHandedOverAsync(new LastHandedOver(task, toldIds, approved.CurrentRound.AuthorId), cancellationToken);
    }

    public Task TakeBackAsync(ExpectedDeliverable item, CancellationToken cancellationToken) => TakeBackAsync([item], cancellationToken);

    public async Task TakeBackAsync(Attachment deleted, CancellationToken cancellationToken)
    {
        long? roundId = deleted.ReviewRoundId;
        List<ExpectedDeliverable> items = await db.ExpectedDeliverables.Include(item => item.Kind).Include(item => item.Task)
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
        if (item.DeliverableId is not null)
            await reviews.FindAsync(item.TaskId, cancellationToken);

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
            if (OfferedWork.Of(deliverable) is not { } offered || (item.Kind is { } kind ? !kind.Carried.Takes(offered) : !item.IsReviewed))
                throw new RefusedException(Refusal.UnknownDeliverable);
        }
        else if (item.Kind is not null)
            throw new RefusedException(Refusal.UnknownAttachment);
    }

    private Task TakeBackAsync(IReadOnlyList<ExpectedDeliverable> items, CancellationToken cancellationToken) =>
        MoveAsync(items, new Move(ActivityKind.ExpectedDeliverableTakenBack, moved => moved.Miss()), cancellationToken);

    /// <summary>Makes <paramref name="move" /> of <paramref name="items" />, one or more of one task, and records it; when handing over was what left nothing missing, tells the asking side.</summary>
    private async Task MoveAsync(IReadOnlyList<ExpectedDeliverable> items, Move move, CancellationToken cancellationToken)
    {
        TaskItem task = items[0].Task;
        List<ExpectedDeliverable> list = await db.ExpectedDeliverables.Where(item => item.TaskId == task.Id).ToListAsync(cancellationToken);
        ExpectedProgress before = ProgressOf(list);
        foreach (ExpectedDeliverable item in items)
        {
            move.Make(item);
            if (move.Kind is { } kind)
                activity.Record(task, ActivityChange.OfExpected(kind, item.GoesBy) with { Reason = move.Reason });
        }

        bool hasStoppedMissing = !before.HasNothingMissing && ProgressOf(list).HasNothingMissing;
        if (hasStoppedMissing && move.Kind == ActivityKind.ExpectedDeliverableHandedOver)
            await notices.ProduceExpectedHandedOverAsync(new LastHandedOver(task, await expected.ReadAskingPersonIdsAsync(task, cancellationToken), actor.RequireMaker().PersonId), cancellationToken);
    }

    /// <summary>The progress of <paramref name="list" />, those taken off it aside.</summary>
    private ExpectedProgress ProgressOf(IEnumerable<ExpectedDeliverable> list) =>
        ExpectedProgress.Of(list.Where(item => db.Entry(item).State != EntityState.Deleted).Select(item => item.State));

    /// <summary>A change to where an Expected deliverable stands: the entry that records it, null for none, what makes it, and the reason given, null for none.</summary>
    private readonly record struct Move(ActivityKind? Kind, Action<ExpectedDeliverable> Make, string? Reason = null);
}
