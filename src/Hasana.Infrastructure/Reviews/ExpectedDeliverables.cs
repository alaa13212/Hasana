using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ExpectedDeliverables(HasanaDbContext db, ITaskReviews reviews, IChangeActor actor) : IExpectedDeliverables
{
    public async Task<ExpectedDeliverablesView> ReadAsync(TaskItem task, bool canChangeTask, CancellationToken cancellationToken)
    {
        List<ExpectedDeliverable> items = await db.ExpectedDeliverables.AsNoTracking()
            .Include(item => item.Kind).Include(item => item.Approver).Include(item => item.ApproverTeam)
            .Include(item => item.Attachment!.AddedBy)
            .Include(item => item.Deliverable!.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .Include(item => item.Deliverable!.Rounds).ThenInclude(round => round.Verdicts)
            .Include(item => item.Deliverable!.Rounds).ThenInclude(round => round.Asks)
            .Include(item => item.Deliverable!.Reviewers)
            .AsSplitQuery()
            .Where(item => item.TaskId == task.Id)
            .OrderBy(item => item.Id)
            .ToListAsync(cancellationToken);
        return ExpectedDeliverablesView.From(items, await ReadViewerAsync(task, canChangeTask, cancellationToken));
    }

    public Task<ExpectedDeliverable?> FindAsync(long taskId, long id, CancellationToken cancellationToken) =>
        db.ExpectedDeliverables.Include(item => item.Kind).SingleOrDefaultAsync(item => item.Id == id && item.TaskId == taskId, cancellationToken);

    public async Task<ExpectedViewer> ReadViewerAsync(TaskItem task, bool canChangeTask, CancellationToken cancellationToken) =>
        new(actor.PersonId, await MayWriteAsync(task, cancellationToken), canChangeTask, task.IsClosed)
        {
            IsClosedByReview = task.IsClosed && (await reviews.FindAsync(task.Id, cancellationToken))?.IsClosing(task.Status) == true,
            AssigneeId = task.AssigneeId,
        };

    public async Task<IReadOnlySet<long>> ReadFixedAttachmentIdsAsync(TaskItem task, CancellationToken cancellationToken) =>
        ExpectedDeliverable.CheckLoseWork(task) is null
            ? new HashSet<long>()
            : await db.ExpectedDeliverables.Where(item => item.TaskId == task.Id && item.AttachmentId != null).Select(item => item.AttachmentId!.Value).ToHashSetAsync(cancellationToken);

    public async Task<IReadOnlySet<long>> ReadAskingPersonIdsAsync(TaskItem task, CancellationToken cancellationToken) =>
        task.AskingPersonIds(await db.ReadHandOffsAsync(task.Id, cancellationToken), await db.CreatorIdsOf(task.Id).FirstOrDefaultAsync(cancellationToken));

    /// <summary>Whether the caller is of the asking side of <paramref name="task" />, or dispatches the work of its team.</summary>
    private async Task<bool> MayWriteAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (actor.PersonId is not { } personId)
            return false;

        if ((await actor.RightsInAsync(task.AssigningTeamId, cancellationToken)).Has(TeamRight.Dispatch))
            return true;

        return (await ReadAskingPersonIdsAsync(task, cancellationToken)).Contains(personId);
    }
}
