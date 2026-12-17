using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted comments.</summary>
internal sealed class CommentDeletions(HasanaDbContext db, IWorkChanges changes, ITaskRemoval removal, IDeletedContainers containers, IRichText richText) : IDeletedKindHandler
{
    /// <summary>How many characters of a comment the deleted list shows.</summary>
    public const int EXCERPT_LENGTH = 80;

    public DeletedKind Kind => DeletedKind.Comment;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Comments.IgnoreQueryFilters().AsNoTracking()
            .Where(comment => comment.DeletedAt != null)
            .Select(comment => new
            {
                comment.Id,
                comment.Body,
                FileIds = comment.Attachments.Select(file => file.Id).ToList(),
                comment.TaskId,
                Within = comment.Task.Name,
                comment.Task.ProjectId,
                comment.DeletedBy,
                DeletedAt = comment.DeletedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        DeletedContainerLookup lookup = await containers.LoadAsync(rows.Select(row => row.TaskId).Distinct().ToArray(), cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(rows.Select(row => WordsOf(row.Body, row.FileIds)).ToList(), EXCERPT_LENGTH, cancellationToken);
        return rows.Select((row, index) => DeletedItem.From(Kind, new DeletedRow(row.Id, excerpts[index], row.Within, row.DeletedBy!, row.DeletedAt) { DeletedWithin = lookup.OfTask(new TaskPlace(row.TaskId, row.ProjectId), true) })).ToList();
    }

    /// <summary>The body of a comment, or nothing when it only shows or links <paramref name="ownFileIds" />, its own files.</summary>
    public static string WordsOf(string body, IReadOnlyCollection<long> ownFileIds) => body.HasWordsBesides(ownFileIds) ? body : string.Empty;

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        long taskId = await db.Comments.IgnoreQueryFilters().Where(comment => comment.Id == id && comment.DeletedAt != null).Select(comment => (long?)comment.TaskId).SingleOrDefaultAsync(cancellationToken)
                      ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            Comment comment = await db.Comments.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            if (!await db.Tasks.AnyAsync(task => task.Id == taskId, cancellationToken))
                throw new RefusedException(Refusal.DeletedWithin);

            comment.Restore();
        }, cancellationToken);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long id = target.Id;
        long? taskId = await db.Comments.IgnoreQueryFilters().Where(comment => comment.Id == id).Select(comment => (long?)comment.TaskId).SingleOrDefaultAsync(cancellationToken);
        if (taskId is null)
            return false;

        bool isPurged = false;
        await changes.ChangeTasksAsync([taskId.Value], async () =>
        {
            IQueryable<Comment> rows = db.Comments.IgnoreQueryFilters().Where(comment => comment.Id == id && comment.DeletedAt != null && (target.OlderThan == null || comment.DeletedAt <= target.OlderThan));
            isPurged = await rows.AnyAsync(cancellationToken);
            if (!isPurged)
                return;

            string[] keys = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.CommentId == id && attachment.StorageKey != null).Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
            await changes.DeleteInBulkAsync(rows, [new LiveItem(LiveItemKind.Task, taskId.Value)], cancellationToken);
            await removal.ReleaseAsync(keys, cancellationToken);
        }, cancellationToken);
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await db.Comments.IgnoreQueryFilters().Where(comment => comment.DeletedAt <= cutOff).Select(comment => comment.Id).ToListAsync(cancellationToken);
}
