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

internal sealed class ExpectedMoves(HasanaDbContext db, IExpectedDeliverables expected, IActivityLog activity, INoticeProducer notices, IChangeActor actor) : IExpectedMoves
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
        return MoveAsync([item], new Move(ActivityKind.ExpectedDeliverableHandedOver, moved =>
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
        List<ExpectedDeliverable> items = await db.ExpectedDeliverables.Include(item => item.Kind).Include(item => item.Task)
            .Where(item => item.AttachmentId == deleted.Id
                           || (roundId != null && item.Kind!.Carries == DeliverableCarries.File && item.Deliverable!.Rounds.Any(round => round.Id == roundId)))
            .ToListAsync(cancellationToken);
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
        await MoveAsync([item], new Move(ActivityKind.ExpectedDeliverablePutBack, moved => moved.Miss()), cancellationToken);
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
            if (item.Kind is not { } kind || !kind.Carried.Takes(FinishedWork.Of(deliverable)))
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
            activity.Record(task, ActivityChange.OfExpected(move.Kind, item.GoesBy) with { Reason = move.Reason });
        }

        bool hasStoppedMissing = !before.HasNothingMissing && ProgressOf(list).HasNothingMissing;
        if (hasStoppedMissing && move.Kind == ActivityKind.ExpectedDeliverableHandedOver)
            await notices.ProduceExpectedHandedOverAsync(task, await expected.ReadAskingPersonIdsAsync(task, cancellationToken), cancellationToken);
    }

    /// <summary>The progress of <paramref name="list" />, those taken off it aside.</summary>
    private ExpectedProgress ProgressOf(IEnumerable<ExpectedDeliverable> list) =>
        ExpectedProgress.Of(list.Where(item => db.Entry(item).State != EntityState.Deleted).Select(item => item.State));

    /// <summary>A change to where an Expected deliverable stands: the entry that records it, what makes it, and the reason given, null for none.</summary>
    private readonly record struct Move(ActivityKind Kind, Action<ExpectedDeliverable> Make, string? Reason = null);
}
