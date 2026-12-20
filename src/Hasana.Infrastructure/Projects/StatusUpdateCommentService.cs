using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class StatusUpdateCommentService(
    HasanaDbContext db,
    IWorkChanges changes,
    IVisibility visibility,
    IRichText richText,
    IMarkdownText markdownText,
    INoticeProducer notices,
    IChangeActor actor,
    TimeProvider clock) : IStatusUpdateCommentService
{
    public async Task<IReadOnlyList<CommentView>> GetCommentsAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        await RequireReadableAsync(statusUpdateId, Refusal.UnknownStatusUpdate, cancellationToken);
        long me = actor.RequirePersonId();
        List<StatusUpdateComment> comments = await db.StatusUpdateComments.AsNoTracking().Include(comment => comment.Author)
            .Where(comment => comment.StatusUpdateId == statusUpdateId && (comment.DeletedAt == null || comment.AuthorId == me))
            .OrderBy(comment => comment.CreatedAt).ThenBy(comment => comment.Id)
            .ToListAsync(cancellationToken);
        List<CommentView> views = new();
        foreach (StatusUpdateComment comment in comments)
        {
            string html = await richText.RenderAsync(comment.Body, cancellationToken);
            views.Add(new CommentView(comment.Id, PersonSummary.Of(comment.Author, comment.IsByAgent), html, comment.CreatedAt, comment.IsDeleted, comment.AuthorId == me));
        }

        return views;
    }

    public async Task<long> AddCommentAsync(NewStatusUpdateCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText body = TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdownText);
        long projectId = await RequireReadableAsync(form.StatusUpdateId, Refusal.UnknownStatusUpdate, cancellationToken);
        StatusUpdateComment added = null!;
        await changes.ChangeProjectAsReaderAsync(projectId, async _ =>
        {
            StatusUpdate update = await db.StatusUpdates.SingleOrDefaultAsync(item => item.Id == form.StatusUpdateId, cancellationToken)
                                  ?? throw new RefusedException(Refusal.UnknownStatusUpdate);
            added = new StatusUpdateComment { StatusUpdate = update, AuthorId = actor.RequirePersonId(), IsByAgent = actor.IsAgent, CreatedAt = clock.GetUtcNow() };
            added.Write(body);
            db.StatusUpdateComments.Add(added);
            await notices.ProduceStatusUpdateCommentAsync(added, cancellationToken);
        }, cancellationToken);
        return added.Id;
    }

    public Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken) =>
        ChangeOwnAsync(commentId, comment =>
        {
            if (!comment.IsDeleted)
                comment.Delete(actor.RequirePersonId(), clock.GetUtcNow());
        }, cancellationToken);

    public Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken) =>
        ChangeOwnAsync(commentId, comment =>
        {
            if (comment.IsDeleted)
                comment.Restore();
        }, cancellationToken);

    /// <summary>The id of the project of the Status update with <paramref name="statusUpdateId" />; refuses with <paramref name="unknown" /> unless the caller may read it.</summary>
    private async Task<long> RequireReadableAsync(long statusUpdateId, Refusal unknown, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return await db.StatusUpdates.Where(update => update.Id == statusUpdateId && readable.Contains(update.ProjectId)).Select(update => (long?)update.ProjectId)
                   .SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(unknown);
    }

    /// <summary>
    ///     Changes a comment the caller wrote; refuses with <see cref="Refusal.UnknownComment" /> for a comment they may not see and
    ///     <see cref="Refusal.CommentChangeNotAllowed" /> for another's.
    /// </summary>
    private async Task ChangeOwnAsync(long commentId, Action<StatusUpdateComment> change, CancellationToken cancellationToken)
    {
        long statusUpdateId = await db.StatusUpdateComments.Where(comment => comment.Id == commentId).Select(comment => (long?)comment.StatusUpdateId).SingleOrDefaultAsync(cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownComment);
        long projectId = await RequireReadableAsync(statusUpdateId, Refusal.UnknownComment, cancellationToken);
        await changes.ChangeProjectAsReaderAsync(projectId, async _ =>
        {
            StatusUpdateComment comment = await db.StatusUpdateComments.Include(item => item.StatusUpdate).SingleOrDefaultAsync(item => item.Id == commentId, cancellationToken)
                                          ?? throw new RefusedException(Refusal.UnknownComment);
            if (comment.AuthorId != actor.RequirePersonId())
                throw new RefusedException(comment.IsDeleted ? Refusal.UnknownComment : Refusal.CommentChangeNotAllowed);

            change(comment);
        }, cancellationToken);
    }
}
