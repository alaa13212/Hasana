using Hasana.Application.Comments;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.MyWork;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Comments;

internal sealed class CommentService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, ICommentWriter writer, IDraftClearing drafts, IRichText richText, IMarkdownText markdownText, INoticeProducer notices, IMyTaskPlaces places, ICurrentSession session, TimeProvider clock) : ICommentService
{
    public async Task<IReadOnlyList<CommentView>> GetCommentsAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        long me = session.RequirePersonId();
        List<Comment> comments = await db.Comments.AsNoTrackingWithIdentityResolution().Include(comment => comment.Author)
            .Include(comment => comment.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .Where(comment => comment.TaskId == taskId && (comment.DeletedAt == null || comment.AuthorId == me))
            .OrderBy(comment => comment.CreatedAt).ThenBy(comment => comment.Id)
            .ToListAsync(cancellationToken);
        List<CommentView> views = new();
        foreach (Comment comment in comments)
        {
            string html = await richText.RenderAsync(comment.Body, cancellationToken);
            views.Add(new CommentView(comment.Id, PersonSummary.Of(comment.Author, comment.IsByAgent), html, comment.CreatedAt, comment.IsDeleted, comment.AuthorId == me,
                comment.IsDeleted ? [] : comment.Attachments.ToViews(_ => comment.AuthorId == me)));
        }

        return views;
    }

    public async Task<long> AddCommentAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Comment? added = null;
        long[] held = [form.TaskId, .. TextLimit.OF_POSTED_COMMENT.Store(form.Body, markdownText).Value.Mentions().TaskIds()];
        await changes.ChangeTasksAsync(held, async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            added = await writer.AddAsync(form, cancellationToken);
            await AnswerAsync(task, added, cancellationToken);
            await drafts.ClearAsync(form.TaskId, DraftKind.Comment, cancellationToken);
        }, cancellationToken);
        return added!.Id;
    }

    public async Task<string> PreviewCommentAsync(string markdown, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(new NewCommentForm { Body = markdown });
        StoredText stored = TextLimit.OF_POSTED_COMMENT.Store(markdown, markdownText);
        return await richText.RenderAsync(stored.Value, cancellationToken);
    }

    public async Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken) =>
        await ChangeOwnAsync(commentId, comment =>
        {
            if (!comment.IsDeleted)
                comment.Delete(session.RequirePersonId(), clock.GetUtcNow());
        }, cancellationToken);

    public async Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken) =>
        await ChangeOwnAsync(commentId, comment =>
        {
            if (comment.IsDeleted)
                comment.Restore();
        }, cancellationToken);

    /// <summary>Takes a comment of the Requester as the answer to an open question, which brings the task back to its assignee.</summary>
    private async Task AnswerAsync(TaskItem task, Comment comment, CancellationToken cancellationToken)
    {
        if (task.QuestionAskedById is null || task.RequesterId != comment.AuthorId)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        await notices.ProduceAnswerAsync(task, comment, cancellationToken);
        task.QuestionAskedById = null;
        if (!task.IsWithReviewers)
            await places.BringBackAsync(task, cancellationToken);
    }

    /// <summary>Changes a comment the caller wrote, refused as <see cref="FindOwnAsync" /> refuses.</summary>
    private async Task ChangeOwnAsync(long commentId, Action<Comment> change, CancellationToken cancellationToken)
    {
        long taskId = (await FindOwnAsync(commentId, cancellationToken)).TaskId;
        await changes.ChangeTasksAsync([taskId], async () => change(await FindOwnAsync(commentId, cancellationToken)), cancellationToken);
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
