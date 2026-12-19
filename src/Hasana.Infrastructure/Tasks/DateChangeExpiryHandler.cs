using Hasana.Application.Jobs;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Sends the notices a move of dates still holds when its Undo token expires, and forgets the move.</summary>
internal sealed class DateChangeExpiryHandler(HasanaDbContext db, IWorkChanges changes, INoticeProducer notices, IChangeActor actor) : IJobHandler<DateChangeExpiry>
{
    public async Task HandleAsync(DateChangeExpiry job, CancellationToken cancellationToken)
    {
        long? taskId = await db.DateChanges.Where(change => change.Id == job.DateChangeId).Select(change => (long?)change.TaskId).SingleOrDefaultAsync(cancellationToken);
        if (taskId is not { } id)
            return;

        await changes.ChangeTasksAsync([id], async () =>
        {
            if (await db.DateChanges.SingleOrDefaultAsync(item => item.Id == job.DateChangeId, cancellationToken) is not { } change)
                return;

            actor.ActLater(change.ActorId);
            if (change.IsNoticeHeld && await db.Tasks.Include(task => task.Project).SingleOrDefaultAsync(task => task.Id == id, cancellationToken) is { } task)
                await notices.ProduceDueDateChangeAsync(task, change.ToNotice(), cancellationToken);

            db.DateChanges.Remove(change);
        }, cancellationToken);
    }
}
