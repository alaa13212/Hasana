using Hasana.Application.Likes;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Likes;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Likes;

internal sealed class LikeService(HasanaDbContext db, IWorkChanges changes, IGoalAccess goals, IVisibility visibility, IChangeActor actor) : ILikeService
{
    public Task SetLikeAsync(LikeForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return form.Kind switch
        {
            LikedKind.Task => SetOnTaskAsync(form, cancellationToken),
            LikedKind.Comment => SetOnCommentAsync(form, cancellationToken),
            LikedKind.StatusUpdate => SetOnStatusUpdateAsync(form, cancellationToken),
            LikedKind.GoalStatusUpdate => SetOnGoalStatusUpdateAsync(form, cancellationToken),
            _ => throw new InvalidOperationException($"Likes: nothing of kind {form.Kind} is liked."),
        };
    }

    private Task SetOnTaskAsync(LikeForm form, CancellationToken cancellationToken) =>
        changes.ChangeTaskAsReaderAsync(form.ItemId,
            task => SetAsync(db.TaskLikes.Where(like => like.TaskId == task.Id), form.IsLiked ? new TaskLike { TaskId = task.Id, PersonId = actor.RequirePersonId() } : null, cancellationToken),
            cancellationToken);

    private async Task SetOnCommentAsync(LikeForm form, CancellationToken cancellationToken)
    {
        long taskId = (await FindCommentAsync(form.ItemId, cancellationToken)).TaskId;
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            Comment comment = await FindCommentAsync(form.ItemId, cancellationToken);
            CommentLike? wanted = form.IsLiked ? new CommentLike { Comment = comment, PersonId = actor.RequirePersonId() } : null;
            await SetAsync(db.CommentLikes.Where(like => like.CommentId == comment.Id), wanted, cancellationToken);
        }, cancellationToken);
    }

    private async Task SetOnStatusUpdateAsync(LikeForm form, CancellationToken cancellationToken)
    {
        long projectId = (await FindStatusUpdateAsync(form.ItemId, cancellationToken)).ProjectId;
        await changes.ChangeOnProjectAsync(projectId, async () =>
        {
            StatusUpdate update = await FindStatusUpdateAsync(form.ItemId, cancellationToken);
            StatusUpdateLike? wanted = form.IsLiked ? new StatusUpdateLike { StatusUpdate = update, PersonId = actor.RequirePersonId() } : null;
            await SetAsync(db.StatusUpdateLikes.Where(like => like.StatusUpdateId == update.Id), wanted, cancellationToken);
        }, cancellationToken);
    }

    private async Task SetOnGoalStatusUpdateAsync(LikeForm form, CancellationToken cancellationToken)
    {
        long goalId = (await FindGoalStatusUpdateAsync(form.ItemId, cancellationToken)).GoalId;
        await goals.ChangeAsReaderAsync(goalId, async _ =>
        {
            GoalStatusUpdate update = await FindGoalStatusUpdateAsync(form.ItemId, cancellationToken);
            GoalStatusUpdateLike? wanted = form.IsLiked ? new GoalStatusUpdateLike { StatusUpdate = update, PersonId = actor.RequirePersonId() } : null;
            await SetAsync(db.GoalStatusUpdateLikes.Where(like => like.StatusUpdateId == update.Id), wanted, cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Makes <paramref name="wanted" />, null for none, the caller's Like among those <paramref name="given" /> to a thing.</summary>
    private async Task SetAsync<TLike>(IQueryable<TLike> given, TLike? wanted, CancellationToken cancellationToken) where TLike : class, ILike
    {
        long personId = actor.RequirePersonId();
        TLike? standing = await given.SingleOrDefaultAsync(like => like.PersonId == personId, cancellationToken);
        if (standing is null && wanted is not null)
            db.Add(wanted);
        else if (standing is not null && wanted is null)
            db.Remove(standing);
    }

    /// <summary>The comment, not deleted, on a task the caller may read; refuses with <see cref="Refusal.UnknownComment" />.</summary>
    private async Task<Comment> FindCommentAsync(long commentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Comments.Where(comment => comment.Id == commentId && comment.DeletedAt == null)
                   .WherePart(comment => comment.Task, scope.Tasks)
                   .SingleOrDefaultAsync(cancellationToken)
               ?? throw new RefusedException(Refusal.UnknownComment);
    }

    /// <summary>The Status update of a project the caller may read; refuses with <see cref="Refusal.UnknownStatusUpdate" />.</summary>
    private async Task<StatusUpdate> FindStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.StatusUpdates.ReadableIn(scope).FindStatusUpdateAsync(statusUpdateId, cancellationToken);
    }

    /// <summary>The Status update of a goal the caller may read; refuses with <see cref="Refusal.UnknownStatusUpdate" />.</summary>
    private async Task<GoalStatusUpdate> FindGoalStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.GoalStatusUpdates.WherePart(update => update.Goal, scope.Goals).FindStatusUpdateAsync(statusUpdateId, cancellationToken);
    }
}
