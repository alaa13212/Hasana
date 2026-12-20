using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted comments on Status updates.</summary>
internal sealed class StatusUpdateCommentDeletions(HasanaDbContext db, IWorkChanges changes, IDeletedContainers containers, IRichText richText) : IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.StatusUpdateComment;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.StatusUpdateComments.AsNoTracking()
            .Where(comment => comment.DeletedAt != null)
            .Select(comment => new { comment.Id, comment.Body, Within = comment.StatusUpdate.Title, comment.StatusUpdate.ProjectId, comment.DeletedBy, DeletedAt = comment.DeletedAt!.Value })
            .ToListAsync(cancellationToken);
        DeletedContainerLookup lookup = await containers.LoadAsync([], cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(rows.Select(row => row.Body).ToList(), CommentDeletions.EXCERPT_LENGTH, cancellationToken);
        return rows.Select((row, index) => DeletedItem.From(Kind, new DeletedRow(row.Id, excerpts[index], row.Within, row.DeletedBy!, row.DeletedAt) { DeletedWithin = lookup.OfProject(row.ProjectId) })).ToList();
    }

    public async Task RestoreAsync(long id, CancellationToken cancellationToken)
    {
        long projectId = await ProjectIdOfAsync(id, cancellationToken) ?? throw new RefusedException(Refusal.UnknownDeletedItem);
        await changes.ChangeProjectsAsync([projectId], async () =>
        {
            StatusUpdateComment comment = await db.StatusUpdateComments.Include(item => item.StatusUpdate).SingleOrDefaultAsync(item => item.Id == id && item.DeletedAt != null, cancellationToken)
                                          ?? throw new RefusedException(Refusal.UnknownDeletedItem);
            if (!await db.Projects.AnyAsync(project => project.Id == projectId, cancellationToken))
                throw new RefusedException(Refusal.DeletedWithin);

            comment.Restore();
        }, cancellationToken);
    }

    public async Task<bool> PurgeAsync(PurgeTarget target, CancellationToken cancellationToken)
    {
        long id = target.Id;
        if (await ProjectIdOfAsync(id, cancellationToken) is not { } projectId)
            return false;

        bool isPurged = false;
        await changes.ChangeProjectsAsync([projectId], async () =>
        {
            IQueryable<StatusUpdateComment> rows = db.StatusUpdateComments.Where(comment => comment.Id == id && comment.DeletedAt != null && (target.OlderThan == null || comment.DeletedAt <= target.OlderThan));
            isPurged = await rows.AnyAsync(cancellationToken);
            if (isPurged)
                await changes.DeleteInBulkAsync(rows, [new LiveItem(LiveItemKind.Project, projectId)], cancellationToken);
        }, cancellationToken);
        return isPurged;
    }

    public async Task<IReadOnlyList<long>> ExpiredAsync(DateTimeOffset cutOff, CancellationToken cancellationToken) =>
        await db.StatusUpdateComments.Where(comment => comment.DeletedAt <= cutOff).Select(comment => comment.Id).ToListAsync(cancellationToken);

    /// <summary>The id of the project whose Status update the deleted comment with <paramref name="id" /> is on; null for none.</summary>
    private Task<long?> ProjectIdOfAsync(long id, CancellationToken cancellationToken) =>
        db.StatusUpdateComments.Where(comment => comment.Id == id && comment.DeletedAt != null).Select(comment => (long?)comment.StatusUpdate.ProjectId).SingleOrDefaultAsync(cancellationToken);
}
