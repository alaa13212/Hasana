using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Comments;

internal sealed class CommentService(HasanaDbContext db, ITaskAccess tasks, IRichText richText, INoticeProducer notices, ICurrentSession session, TimeProvider clock) : ICommentService
{
    public async Task<IReadOnlyList<CommentView>> GetCommentsAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        long me = session.RequirePersonId();
        List<Comment> comments = await db.Comments.AsNoTracking().Include(comment => comment.Author)
            .Where(comment => comment.TaskId == taskId && (comment.DeletedAt == null || comment.AuthorId == me))
            .OrderBy(comment => comment.CreatedAt).ThenBy(comment => comment.Id)
            .ToListAsync(cancellationToken);
        List<CommentView> views = new();
        foreach (Comment comment in comments)
        {
            string html = await richText.RenderAsync(comment.Body, cancellationToken);
            views.Add(new CommentView(comment.Id, PersonSummary.From(comment.Author), comment.Body, html, comment.CreatedAt, comment.IsDeleted, comment.AuthorId == me));
        }

        return views;
    }

    public async Task<long> AddCommentAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        Comment added = new() { TaskId = form.TaskId, AuthorId = session.RequirePersonId(), Body = form.Body.Trim(), CreatedAt = clock.GetUtcNow() };
        added.Mentions.AddRange(added.Body.Mentions().Select(link => link.ToMention()));
        db.Comments.Add(added);
        await notices.ProduceMentionsAsync(added, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
    }

    public async Task<string> PreviewCommentAsync(string markdown, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(new NewCommentForm { Body = markdown });
        return await richText.RenderAsync(markdown, cancellationToken);
    }

    public async Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken)
    {
        Comment comment = await FindOwnAsync(commentId, cancellationToken);
        if (comment.IsDeleted)
            return;

        comment.Delete(session.RequirePersonId(), clock.GetUtcNow());
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken)
    {
        Comment comment = await FindOwnAsync(commentId, cancellationToken);
        if (!comment.IsDeleted)
            return;

        comment.Restore();
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The comment the caller wrote; refuses with <see cref="Refusal.UnknownComment" /> for a comment they may not see and <see cref="Refusal.CommentChangeNotAllowed" /> for another's.</summary>
    private async Task<Comment> FindOwnAsync(long commentId, CancellationToken cancellationToken)
    {
        Comment comment = await db.Comments.SingleOrDefaultAsync(candidate => candidate.Id == commentId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownComment);
        long me = session.RequirePersonId();
        try
        {
            await tasks.RequireReadAsync(comment.TaskId, cancellationToken);
        }
        catch (RefusedException)
        {
            throw new RefusedException(Refusal.UnknownComment);
        }

        if (comment.AuthorId == me)
            return comment;

        throw new RefusedException(comment.IsDeleted ? Refusal.UnknownComment : Refusal.CommentChangeNotAllowed);
    }
}
