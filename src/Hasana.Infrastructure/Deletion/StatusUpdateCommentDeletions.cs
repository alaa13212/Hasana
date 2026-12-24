using Hasana.Application.Deletion;
using System.Linq.Expressions;
using Hasana.Application.LiveUpdates;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted comments on Status updates.</summary>
internal sealed class StatusUpdateCommentDeletions(HasanaDbContext db, IWorkChanges changes, IDeletedContainers containers, IRichText richText) : CommentDeletionsBase<StatusUpdateComment>, IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.StatusUpdateComment;

    protected override IQueryable<StatusUpdateComment> Rows => db.StatusUpdateComments;

    protected override Expression<Func<StatusUpdateComment, long>> PlaceOf => comment => comment.StatusUpdate.ProjectId;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await db.StatusUpdateComments.AsNoTracking()
            .Where(comment => comment.DeletedAt != null)
            .Select(comment => new { comment.Id, comment.Body, Within = comment.StatusUpdate.Title, comment.StatusUpdate.ProjectId, comment.DeletedBy, DeletedAt = comment.DeletedAt!.Value })
            .ToListAsync(cancellationToken);
        DeletedContainerLookup lookup = await containers.LoadAsync([], cancellationToken);
        IReadOnlyList<string> excerpts = await richText.ExcerptAsync(rows.Select(row => row.Body), CommentDeletions.EXCERPT_LENGTH, cancellationToken);
        return rows.Select((row, index) => DeletedItem.From(Kind, new DeletedReadout(row.Id, excerpts[index], row.Within, row.DeletedBy!, row.DeletedAt) { DeletedWithin = lookup.OfProject(row.ProjectId) })).ToList();
    }

    protected override Task HoldAsync(long placeId, Func<Task> decide, CancellationToken cancellationToken) => changes.ChangeOnProjectAsync(placeId, decide, cancellationToken);

    protected override Task<bool> PlaceStandsAsync(long placeId, CancellationToken cancellationToken) => db.Projects.AnyAsync(project => project.Id == placeId, cancellationToken);

    protected override LiveItem LiveItemOf(long placeId) => new(LiveItemKind.Project, placeId);

    protected override Task<StatusUpdateComment?> FindDeletedAsync(long id, CancellationToken cancellationToken) =>
        Rows.Include(comment => comment.StatusUpdate).SingleOrDefaultAsync(comment => comment.Id == id && comment.DeletedAt != null, cancellationToken);

    protected override Task DeleteAsync(PurgedComment<StatusUpdateComment> purged, CancellationToken cancellationToken) => changes.DeleteInBulkAsync(purged.Rows, [purged.Watcher], cancellationToken);
}
