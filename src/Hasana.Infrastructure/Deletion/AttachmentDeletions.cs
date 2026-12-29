using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted attachments.</summary>
internal sealed class AttachmentDeletions(HasanaDbContext db, IWorkChanges changes, IActivityLog activity, IProjectActivityLog projectActivity, IRecordedDecisionLog decisionHistory, ITaskRemoval removal, IDeletedContainers containers, IWizardAnswerKeeper wizardAnswers, IWizardAsks wizardAsks, ITaskReviews reviews, IRichText richText) : IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.Attachment;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(attachment => attachment.DeletedAt != null)
            .Select(attachment => new
            {
                attachment.Id,
                attachment.Name,
                attachment.TaskId,
                Within = attachment.Task != null ? attachment.Task.Name : attachment.RecordedDecision != null ? attachment.RecordedDecision.What : attachment.Project!.Name,
                ProjectId = attachment.Task != null ? attachment.Task.ProjectId : attachment.ProjectId!.Value,
                CommentBody = attachment.Comment != null && attachment.Comment.DeletedAt != null
                    ? attachment.Comment.Body
                    : null,
                CommentFileIds = attachment.Comment!.Attachments.Select(file => file.Id).ToList(),
                attachment.DeletedBy,
                DeletedAt = attachment.DeletedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        DeletedContainerLookup lookup = await containers.LoadAsync(rows.Select(row => row.TaskId).OfType<long>().Distinct().ToArray(), cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(rows.Select(row => new ExcerptSource(row.CommentBody ?? string.Empty, row.CommentFileIds)).ToList(), CommentDeletions.EXCERPT_LENGTH, cancellationToken);
        return rows.Select((row, index) => DeletedItem.From(Kind, new DeletedReadout(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt)
        {
            DeletedWithin = row.TaskId is { } taskId
                ? lookup.OfTask(new TaskPlace(taskId, row.ProjectId), true) ?? (row.CommentBody is null ? null : new DeletedContainer(DeletedKind.Comment, excerpts[index]))
                : lookup.OfProject(row.ProjectId),
        })).ToList();
    }

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        AttachmentHolder holder = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == id && attachment.DeletedAt != null).Select(AttachmentHolder.Of)
                                      .SingleOrDefaultAsync(cancellationToken)
                                  ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        Func<Task> restoreToTask = async () =>
        {
            long taskId = holder.TaskId!.Value;
            Attachment attachment = await db.Attachments.IgnoreQueryFilters().Include(item => item.Comment).Include(item => item.Answers).SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            TaskItem task = await db.Tasks.Include(item => item.Project).SingleOrDefaultAsync(item => item.Id == taskId, cancellationToken) ?? throw new RefusedException(Refusal.DeletedWithin);
            if (attachment.Comment is { IsDeleted: true })
                throw new RefusedException(Refusal.DeletedWithin);

            if (attachment.Answers is null)
            {
                attachment.Restore();
                await changes.SaveSoFarAsync(cancellationToken);
                await wizardAsks.RenewAsync(id, cancellationToken);
            }
            else
                await wizardAnswers.RestoreAsync(attachment, cancellationToken);

            if (attachment.IsOnRound)
                await NoteOnRoundAsync(task, attachment, cancellationToken);

            if (attachment.CommentId is null)
                activity.Record(task, new ActivityChange(attachment.IsOnRound ? ActivityKind.ReviewAttachmentRestored : ActivityKind.AttachmentRestored, To: attachment.Name));
        };
        await changes.ChangeHoldersAsync([holder], holder.ProjectId is null ? restoreToTask : () => RestoreProjectAttachmentAsync(id, cancellationToken), cancellationToken);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long id = target.Id;
        AttachmentHolder? holder = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == id).Select(AttachmentHolder.Of).SingleOrDefaultAsync(cancellationToken);
        if (holder is null)
            return false;

        bool isPurged = false;
        Func<Task> purge = async () =>
        {
            IQueryable<Attachment> rows = db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.Id == id && attachment.DeletedAt != null && (target.OlderThan == null || attachment.DeletedAt <= target.OlderThan));
            string[] keys = await rows.Where(attachment => attachment.StorageKey != null).Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
            isPurged = await rows.AnyAsync(cancellationToken);
            if (!isPurged)
                return;

            await changes.DeleteInBulkAsync(rows, [holder.Item], cancellationToken);
            await removal.ReleaseAsync(keys, cancellationToken);
        };
        await changes.ChangeHoldersAsync([holder], purge, cancellationToken);

        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.DeletedAt <= cutOff).Select(attachment => attachment.Id).ToListAsync(cancellationToken);

    /// <summary>Counts the return of <paramref name="attachment" /> as a change of the current round it is on, if any.</summary>
    private async Task NoteOnRoundAsync(TaskItem task, Attachment attachment, CancellationToken cancellationToken)
    {
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        if (state.Work is { } review && review.Deliverables.FirstOrDefault(item => item.CurrentRound.Id == attachment.ReviewRoundId) is { } deliverable)
            review.RestoreAttachment(deliverable);

        state.DecisionRequests.FirstOrDefault(item => item.CurrentRound.Id == attachment.DecisionRoundId)?.ChangeAttachments();
    }

    /// <summary>Restores a Key resource to its project, or an attachment to its Recorded decision; the project's row is held.</summary>
    private async Task RestoreProjectAttachmentAsync(long id, CancellationToken cancellationToken)
    {
        Attachment attachment = await db.Attachments.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken)
                                ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        long projectId = attachment.ProjectId!.Value;
        if (!await db.Projects.AnyAsync(project => project.Id == projectId, cancellationToken))
            throw new RefusedException(Refusal.DeletedWithin);

        attachment.Restore();
        if (attachment.RecordedDecisionId is { } decisionId)
            decisionHistory.Record(decisionId, RecordedDecisionChangeKind.AttachmentRestored).AttachmentName = attachment.Name;
        else
            projectActivity.Record(projectId, new ProjectActivityChange(ProjectActivityKind.KeyResourceRestored) { ToLabelOrName = attachment.Name });
    }
}
