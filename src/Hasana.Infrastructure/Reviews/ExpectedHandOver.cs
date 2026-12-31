using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedHandOver(HasanaDbContext db, IExpectedDeliverables expected, IActivityLog activity, INoticeProducer notices) : IExpectedHandOver
{
    public async Task<ExpectedDeliverable> RequireMissingAsync(TaskItem task, long id, CancellationToken cancellationToken)
    {
        ExpectedDeliverable item = await expected.FindAsync(task.Id, id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownExpectedDeliverable);
        item.CheckHandOver(await expected.ReadViewerAsync(task, canChangeTask: true, cancellationToken)).ThrowIfDenied();
        return item;
    }

    public Task HandOverAsync(ExpectedDeliverable item, Attachment attachment, CancellationToken cancellationToken)
    {
        if (item.Kind is not { } kind)
            throw new RefusedException(Refusal.DeliverableKindCarriesOther);

        kind.Carried.CheckHandedOver(attachment.Url).ThrowIfDenied();
        item.HandOver(attachment);
        return FollowUpAsync(item, cancellationToken);
    }

    public async Task FollowUpAsync(ExpectedDeliverable item, CancellationToken cancellationToken)
    {
        activity.Record(item.Task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableHandedOver, item.GoesBy));
        List<ExpectedDeliverable> list = await db.ExpectedDeliverables.Where(other => other.TaskId == item.TaskId).ToListAsync(cancellationToken);
        if (ExpectedProgress.Of(list.Select(other => other.State)).IsComplete)
            await notices.ProduceExpectedHandedOverAsync(item.Task, await expected.ReadAskingPersonIdsAsync(item.Task, cancellationToken), cancellationToken);
    }

    public async Task TakeBackAsync(TaskItem task, Attachment attachment, CancellationToken cancellationToken)
    {
        List<ExpectedDeliverable> items = await db.ExpectedDeliverables.Include(item => item.Kind).Where(item => item.TaskId == task.Id && item.AttachmentId == attachment.Id).ToListAsync(cancellationToken);
        if (items.Count > 0 && task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskExpectedNotChanged);

        foreach (ExpectedDeliverable item in items)
        {
            item.Miss();
            activity.Record(task, ActivityChange.OfExpected(ActivityKind.ExpectedDeliverableTakenBack, item.GoesBy));
        }
    }
}
