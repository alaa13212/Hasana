using Hasana.Application.Comments;
using Hasana.Application.Extensions;
using Hasana.Application.Likes;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Comments;

internal sealed class CommentService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, ICommentWriter writer, IDraftClearing drafts, IRichText richText, IQuestionAnswers answers, IGivenLikes likes, INoticeProducer notices, IProjectAccess projects, IVisibility visibility, ICurrentSession session, ISharedReads reads, TimeProvider clock) : ICommentService, ICommentPages
{
    public Task<IReadOnlyList<CommentView>> GetCommentsAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync<IReadOnlyList<CommentView>>(async () =>
    {
        long[] theirRules = await RequireOwnRulesAsync(taskId, cancellationToken);
        List<Comment> comments = await WithParts(ShownOf(taskId, theirRules)).OrderBy(comment => comment.CreatedAt).ThenBy(comment => comment.Id).ToListAsync(cancellationToken);
        return await ShowAsync(comments, theirRules, cancellationToken);
    });

    public async Task<CommentPage> ReadNewestAsync(long taskId, CommentSlice slice, CancellationToken cancellationToken)
    {
        long[] theirRules = await RequireOwnRulesAsync(taskId, cancellationToken);
        IQueryable<Comment> shown = ShownOf(taskId, theirRules);
        int total = await shown.CountAsync(cancellationToken);
        if (slice.Before is { } before)
            shown = shown.Where(comment => comment.CreatedAt < before.PostedAt || (comment.CreatedAt == before.PostedAt && comment.Id < before.Id));

        List<Comment> read = await WithParts(shown).OrderByDescending(comment => comment.CreatedAt).ThenByDescending(comment => comment.Id).Take(slice.Count + 1).ToListAsync(cancellationToken);
        List<Comment> comments = read.Take(slice.Count).ToList();
        return new CommentPage(await ShowAsync(comments, theirRules, cancellationToken), read.Count > comments.Count ? CommentPosition.Of(comments[^1]) : null, total);
    }

    public async Task<long> AddCommentAsync(NewCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Comment? added = null;
        WrittenComment written = await writer.ReadAsync(form, cancellationToken);
        await changes.ChangeTasksAsync(written.TasksToHold, async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            added = await writer.AddAsync(written, cancellationToken);
            await AnswerAsync(task, added, cancellationToken);
            await drafts.ClearAsync(DraftPlace.OfComment(form.TaskId), cancellationToken);
        }, cancellationToken);
        return added!.Id;
    }

    public async Task EditCommentAsync(EditCommentForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long taskId = (await FindWrittenAsync(form.CommentId, cancellationToken)).TaskId;
        CommentWords edited = writer.Read(form, cancellationToken);
        await changes.ChangeTasksAsync([taskId, .. edited.Mentions.IdsOf(MentionKind.Task)], async () =>
        {
            Comment comment = await FindWrittenAsync(form.CommentId, cancellationToken);
            await writer.EditAsync(comment, edited, cancellationToken);
        }, cancellationToken);
    }

    public async Task DeleteCommentAsync(long commentId, CancellationToken cancellationToken) =>
        await SetStandingAsync(commentId, comment =>
        {
            if (!comment.IsDeleted)
                comment.Delete(session.RequirePersonId(), clock.GetUtcNow());
        }, cancellationToken);

    public async Task RestoreCommentAsync(long commentId, CancellationToken cancellationToken) =>
        await SetStandingAsync(commentId, comment =>
        {
            if (comment.IsDeleted)
                comment.Restore();
        }, cancellationToken);

    /// <summary>What <see cref="ReadOwnRulesAsync" /> finds for the comments of a task; refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read it.</summary>
    private async Task<long[]> RequireOwnRulesAsync(long taskId, CancellationToken cancellationToken)
    {
        await tasks.RequireReadAsync(taskId, cancellationToken);
        return await ReadOwnRulesAsync(db.Comments.Where(comment => comment.TaskId == taskId), cancellationToken);
    }

    /// <summary>The comments of a task the caller is shown: those that stand, and the deleted ones they may restore, their own and those of <paramref name="theirRules" />.</summary>
    private IQueryable<Comment> ShownOf(long taskId, long[] theirRules)
    {
        long me = session.RequirePersonId();
        return db.Comments.Where(comment => comment.TaskId == taskId && (comment.DeletedAt == null || comment.AuthorId == me || theirRules.Contains(comment.RuleId!.Value)));
    }

    private static IQueryable<Comment> WithParts(IQueryable<Comment> comments) => comments.AsNoTrackingWithIdentityResolution().Include(comment => comment.Author).Include(comment => comment.Rule)
        .Include(comment => comment.Attachments).ThenInclude(attachment => attachment.AddedBy);

    private async Task<IReadOnlyList<CommentView>> ShowAsync(List<Comment> comments, long[] theirRules, CancellationToken cancellationToken)
    {
        long me = session.RequirePersonId();
        IReadOnlyDictionary<long, LikesView> given = await likes.ReadOfCommentsAsync(comments.Select(comment => comment.Id).ToArray(), cancellationToken);
        IReadOnlyList<ShownText> bodies = await richText.ShowAllAsync(comments.Select(comment => comment.Body).ToList(), canEdit: true, cancellationToken);
        IReadOnlySet<long> known = await db.ReadKnownRulesAsync(await visibility.GetScopeAsync(cancellationToken), comments.Select(comment => comment.RuleId), cancellationToken);
        return comments.Zip(bodies, (comment, body) => CommentView.OnTask(comment, new CommentReading(body.Html, me)
        {
            Markdown = body.Markdown,
            Likes = given[comment.Id],
            IsRuleKnown = comment.RuleId is { } ruleId && known.Contains(ruleId),
            IsOfTheirRule = comment.RuleId is { } theirs && theirRules.Contains(theirs),
        })).ToList();
    }

    /// <summary>Takes a comment of the Requester as the answer to an open question.</summary>
    private async Task AnswerAsync(TaskItem task, Comment comment, CancellationToken cancellationToken)
    {
        if (task.QuestionAsker.IsNobody || comment.AuthorId is null || task.RequesterId != comment.AuthorId)
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        await answers.TakeAsync(task, comment, cancellationToken);
    }

    /// <summary>The ids of those Rules that added any of <paramref name="comments" /> the caller may take back: those of projects they work on, and of Intakes they are a Dispatcher of.</summary>
    private async Task<long[]> ReadOwnRulesAsync(IQueryable<Comment> comments, CancellationToken cancellationToken)
    {
        var rules = await comments.Where(comment => comment.RuleId != null).Select(comment => new { RuleId = comment.RuleId!.Value, IntakeTeamId = comment.Rule!.TeamId, OwnerId = (long?)comment.Rule.Project!.TeamId }).Distinct().ToListAsync(cancellationToken);
        IReadOnlySet<long> worked = await projects.WorkedAmongAsync(rules.Select(rule => rule.OwnerId).OfType<long>().Distinct(), cancellationToken);
        IReadOnlySet<long> dispatched = await projects.DispatchedAmongAsync(rules.Select(rule => rule.IntakeTeamId).OfType<long>().Distinct(), cancellationToken);
        return rules.Where(rule => rule.IntakeTeamId is { } teamId ? dispatched.Contains(teamId) : rule.OwnerId is { } ownerId && worked.Contains(ownerId)).Select(rule => rule.RuleId).ToArray();
    }

    /// <summary>Deletes or restores a comment of the caller, as <paramref name="change" /> does, with the Inbox items that tell of it; refused as <see cref="FindOwnAsync" /> refuses.</summary>
    private async Task SetStandingAsync(long commentId, Action<Comment> change, CancellationToken cancellationToken)
    {
        long taskId = (await FindOwnAsync(commentId, cancellationToken)).TaskId;
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            Comment comment = await FindOwnAsync(commentId, cancellationToken);
            change(comment);
            await notices.RetellCommentAsync(comment, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>The standing comment the caller wrote, with its mentions, refused as <see cref="FindOwnAsync" /> refuses and with <see cref="Refusal.UnknownComment" /> when it is deleted.</summary>
    private async Task<Comment> FindWrittenAsync(long commentId, CancellationToken cancellationToken)
    {
        Comment comment = await FindOwnAsync(commentId, cancellationToken);
        if (comment.IsDeleted)
            throw new RefusedException(Refusal.UnknownComment);

        if (comment.AuthorId != session.RequirePersonId())
            throw new RefusedException(Refusal.CommentChangeNotAllowed);

        await db.Entry(comment).Collection(written => written.Mentions).LoadAsync(cancellationToken);
        return comment;
    }

    /// <summary>The comment the caller wrote, or that a Rule of a team whose projects they work on added; refuses with <see cref="Refusal.UnknownComment" /> for a comment they may not see and <see cref="Refusal.CommentChangeNotAllowed" /> for another's.</summary>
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

        if (comment.AuthorId == me || (await ReadOwnRulesAsync(db.Comments.Where(candidate => candidate.Id == commentId), cancellationToken)).Length > 0)
            return comment;

        throw new RefusedException(comment.IsDeleted ? Refusal.UnknownComment : Refusal.CommentChangeNotAllowed);
    }
}
