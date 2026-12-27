using Hasana.Application.Comments;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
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
    IDraftClearing drafts,
    IChangeActor actor,
    TimeProvider clock) : IStatusUpdateCommentService
{
    public async Task<IReadOnlyDictionary<long, IReadOnlyList<CommentView>>> GetCommentsAsync(long[] statusUpdateIds, CancellationToken cancellationToken)
    {
        long[] ids = statusUpdateIds.Distinct().ToArray();
        IQueryable<StatusUpdate> readable = await ReadableAsync(cancellationToken);
        if (await readable.CountAsync(update => ids.Contains(update.Id), cancellationToken) != ids.Length)
            throw new RefusedException(Refusal.UnknownStatusUpdate);

        long me = actor.RequirePersonId();
        List<StatusUpdateComment> comments = await db.StatusUpdateComments.AsNoTracking().Include(comment => comment.Author)
            .Where(comment => ids.Contains(comment.StatusUpdateId) && (comment.DeletedAt == null || comment.AuthorId == me))
            .OrderBy(comment => comment.CreatedAt).ThenBy(comment => comment.Id)
            .ToListAsync(cancellationToken);
        Dictionary<long, IReadOnlyList<CommentView>> views = ids.ToDictionary(id => id, _ => (IReadOnlyList<CommentView>)new List<CommentView>());
        IReadOnlyList<ShownText> bodies = await richText.ShowAllAsync(comments.Select(comment => comment.Body).ToList(), canEdit: true, cancellationToken);
        foreach ((StatusUpdateComment comment, ShownText body) in comments.Zip(bodies))
            ((List<CommentView>)views[comment.StatusUpdateId]).Add(CommentView.From(comment, new CommentReading(body.Html, me) { Markdown = body.Markdown }));

        return views;
    }

    public async Task<long> AddCommentAsync(NewStatusUpdateCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long projectId = await db.StatusUpdates.Where(update => update.Id == form.StatusUpdateId).Select(update => (long?)update.ProjectId).SingleOrDefaultAsync(cancellationToken)
                         ?? throw new RefusedException(Refusal.UnknownStatusUpdate);
        await (await ReadableAsync(cancellationToken)).FindStatusUpdateAsync(form.StatusUpdateId, cancellationToken);
        StoredText body = TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdownText, cancellationToken);
        IReadOnlyList<MentionLink> mentioned = body.Value.Mentions(cancellationToken);
        StatusUpdateComment added = null!;
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            StatusUpdate update = await (await ReadableAsync(cancellationToken)).FindStatusUpdateAsync(form.StatusUpdateId, cancellationToken);
            added = new StatusUpdateComment { StatusUpdate = update, AuthorId = actor.RequirePersonId(), IsByAgent = actor.IsAgent, CreatedAt = clock.GetUtcNow() };
            added.Write(body);
            db.StatusUpdateComments.Add(added);
            await notices.ProduceStatusUpdateCommentAsync(added, mentioned, cancellationToken);
            await drafts.ClearAsync(DraftPlace.OfStatusUpdateComment(form.StatusUpdateId), cancellationToken);
        }, cancellationToken);
        return added.Id;
    }

    public Task EditCommentAsync(EditCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText body = TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdownText, cancellationToken);
        return ChangeOwnAsync(form.CommentId, async comment =>
        {
            if (comment.IsDeleted)
                throw new RefusedException(Refusal.UnknownComment);

            IReadOnlyList<MentionLink> added = body.Value.Mentions(cancellationToken).Except(comment.Body.Mentions(cancellationToken)).ToList();
            comment.Edit(body, clock.GetUtcNow());
            if (added.Count > 0)
                await notices.ProduceStatusUpdateCommentMentionsAsync(comment, added, cancellationToken);
        }, cancellationToken);
    }

    public Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken) =>
        ChangeOwnAsync(commentId, comment =>
        {
            if (!comment.IsDeleted)
                comment.Delete(actor.RequirePersonId(), clock.GetUtcNow());

            return Task.CompletedTask;
        }, cancellationToken);

    public Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken) =>
        ChangeOwnAsync(commentId, comment =>
        {
            if (comment.IsDeleted)
                comment.Restore();

            return Task.CompletedTask;
        }, cancellationToken);

    /// <summary>The Status updates of the projects the caller may read.</summary>
    private async Task<IQueryable<StatusUpdate>> ReadableAsync(CancellationToken cancellationToken) => db.StatusUpdates.ReadableIn(await visibility.GetScopeAsync(cancellationToken));

    /// <summary>
    ///     Changes a comment the caller wrote; refuses with <see cref="Refusal.UnknownComment" /> for a comment they may not see and
    ///     <see cref="Refusal.CommentChangeNotAllowed" /> for another's.
    /// </summary>
    private async Task ChangeOwnAsync(long commentId, Func<StatusUpdateComment, Task> change, CancellationToken cancellationToken)
    {
        long projectId = await db.StatusUpdateComments.Where(comment => comment.Id == commentId).Select(comment => (long?)comment.StatusUpdate.ProjectId).SingleOrDefaultAsync(cancellationToken)
                         ?? throw new RefusedException(Refusal.UnknownComment);
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            IQueryable<StatusUpdate> readable = await ReadableAsync(cancellationToken);
            StatusUpdateComment comment = await db.StatusUpdateComments.Include(item => item.StatusUpdate)
                                              .SingleOrDefaultAsync(item => item.Id == commentId && readable.Select(update => update.Id).Contains(item.StatusUpdateId), cancellationToken)
                                          ?? throw new RefusedException(Refusal.UnknownComment);
            if (comment.AuthorId != actor.RequirePersonId())
                throw new RefusedException(comment.IsDeleted ? Refusal.UnknownComment : Refusal.CommentChangeNotAllowed);

            await change(comment);
        }, cancellationToken);
    }
}
