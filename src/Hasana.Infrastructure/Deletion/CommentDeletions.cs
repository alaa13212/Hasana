using Hasana.Application.Deletion;
using System.Linq.Expressions;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted comments.</summary>
internal sealed class CommentDeletions(HasanaDbContext db, IWorkChanges changes, ITaskRemoval removal, IDeletedContainers containers, IRichText richText) : CommentDeletionsBase<Comment>, IDeletedKindHandler
{
    /// <summary>How many characters of a comment the deleted list shows.</summary>
    public const int EXCERPT_LENGTH = 80;

    public DeletedKind Kind => DeletedKind.Comment;

    protected override IQueryable<Comment> Rows => db.Comments.IgnoreQueryFilters();

    protected override Expression<Func<Comment, long>> PlaceOf => comment => comment.TaskId;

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
        return rows.Select((row, index) => DeletedItem.From(Kind, new DeletedReadout(row.Id, excerpts[index], row.Within, row.DeletedBy!, row.DeletedAt) { DeletedWithin = lookup.OfTask(new TaskPlace(row.TaskId, row.ProjectId), true) })).ToList();
    }

    /// <summary>The body of a comment, or nothing when it only shows or links <paramref name="ownFileIds" />, its own files.</summary>
    public static string WordsOf(string body, IReadOnlyCollection<long> ownFileIds) => body.HasWordsBesides(ownFileIds) ? body : string.Empty;

    protected override Task HoldAsync(long placeId, Func<Task> decide, CancellationToken cancellationToken) => changes.ChangeTasksAsync([placeId], decide, cancellationToken);

    protected override Task<bool> PlaceStandsAsync(long placeId, CancellationToken cancellationToken) => db.Tasks.AnyAsync(task => task.Id == placeId, cancellationToken);

    protected override LiveItem LiveItemOf(long placeId) => new(LiveItemKind.Task, placeId);

    protected override async Task DeleteAsync(PurgedComment<Comment> purged, CancellationToken cancellationToken)
    {
        string[] keys = await db.Attachments.IgnoreQueryFilters().Where(attachment => attachment.CommentId == purged.Id && attachment.StorageKey != null).Select(attachment => attachment.StorageKey!).ToArrayAsync(cancellationToken);
        await changes.DeleteInBulkAsync(purged.Rows, [purged.Watcher], cancellationToken);
        await removal.ReleaseAsync(keys, cancellationToken);
    }
}
