using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Organisations;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

internal sealed class AttachmentService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, ITaskReviews reviews, IAttachmentStorage storage, IJobQueue jobs, IActivityLog activity, INoticeProducer notices, IVisibility visibility, ICurrentSession session, UploadCeiling ceiling, TimeProvider clock) : IAttachmentService, IAttachmentContentService
{
    private const long BYTES_PER_MEGABYTE = 1024 * 1024;
    private const string KEY_FORMAT = "N";

    /// <summary>How long an upload for a comment waits to be posted.</summary>
    private static readonly TimeSpan DRAFT_LIFETIME = TimeSpan.FromDays(1);

    public async Task<long> GetSizeLimitAsync(CancellationToken cancellationToken)
    {
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        return organisation.AttachmentSizeLimitWithin(ceiling.Megabytes) * BYTES_PER_MEGABYTE;
    }

    public async Task<long> AddAsync(NewAttachment file, CancellationToken cancellationToken)
    {
        await RequirePlaceAsync(file.Place, cancellationToken);
        long limit = await GetSizeLimitAsync(cancellationToken);
        if (file.Length > limit)
            throw new RefusedException(Refusal.AttachmentTooLarge);

        string key = Guid.NewGuid().ToString(KEY_FORMAT);
        await jobs.EnqueueAtAsync(new ReleaseAttachmentContent(key), clock.GetUtcNow() + DRAFT_LIFETIME, cancellationToken);
        try
        {
            await using LimitedStream content = new(file.Content, limit);
            await storage.SaveAsync(key, content, cancellationToken);
            return await AttachAsync(file.Place, new Attachment { Name = AttachmentName.Clean(file.Name), StorageKey = key, Size = content.Count }, cancellationToken);
        }
        catch
        {
            await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }
    }

    public async Task<AttachmentContent?> OpenAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Attachment? found = await db.ReadableAttachments(scope).AsNoTracking()
            .SingleOrDefaultAsync(attachment => attachment.Id == attachmentId && attachment.StorageKey != null, cancellationToken);
        if (found is null || await storage.OpenAsync(found.StorageKey!, cancellationToken) is not { } content)
            return null;

        return new AttachmentContent(found.Name, AttachmentMedia.Of(found.Name), content);
    }

    public async Task<long> AddLinkAsync(NewLinkForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.Place.IsForComment)
            throw new RefusedException(Refusal.UnknownAttachment);

        return await AttachAsync(form.Place, form.ToLink(), cancellationToken);
    }

    public async Task RemoveAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope readable = await visibility.GetScopeAsync(cancellationToken);
        long taskId = await db.ReadableAttachments(readable).Where(attachment => attachment.Id == attachmentId).Select(attachment => (long?)attachment.TaskId)
                          .SingleOrDefaultAsync(cancellationToken)
                      ?? throw new RefusedException(Refusal.UnknownAttachment);
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            Attachment attachment = await db.ReadableAttachments(scope).Include(item => item.Comment).SingleOrDefaultAsync(item => item.Id == attachmentId, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownAttachment);
            await RemoveHeldAsync(attachment, cancellationToken);
            if (attachment.StorageKey is { } key)
                await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
        }, cancellationToken);
    }

    /// <summary>Takes <paramref name="attachment" /> off the place it is on, once the caller may; its task's row is held.</summary>
    private async Task RemoveHeldAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        if (attachment.Comment is { } comment)
        {
            if (comment.AuthorId != session.RequirePersonId())
                throw new RefusedException(Refusal.AttachmentChangeNotAllowed);

            if (comment.Body.Length == 0 && !await db.Attachments.AnyAsync(other => other.CommentId == comment.Id && other.Id != attachment.Id, cancellationToken))
                throw new RefusedException(Refusal.LastInComment);

            db.Attachments.Remove(attachment);
            return;
        }

        if (attachment.IsDraft)
        {
            db.Attachments.Remove(attachment);
            return;
        }

        TaskItem task = await tasks.FindForChangeAsync(attachment.TaskId, cancellationToken);
        ActivityChange onReview = new(ActivityKind.ReviewAttachmentRemoved, From: attachment.Name);
        if (attachment.ReviewRoundId is { } roundId)
        {
            TaskReviewState state = await ReadOpenReviewsAsync(task, cancellationToken);
            Deliverable deliverable = state.Work!.Deliverables.Single(item => item.Rounds.Any(round => round.Id == roundId));
            RequireOpenRound(deliverable, deliverable.Rounds.Single(round => round.Id == roundId).Number);
            db.Attachments.Remove(attachment);
            await ChangeReviewRoundAsync(new RoundChange(new ReviewedTask(task, state), deliverable, onReview), cancellationToken);
            return;
        }

        if (attachment.DecisionRoundId is { } decisionRoundId)
        {
            TaskReviewState state = await ReadOpenReviewsAsync(task, cancellationToken);
            DecisionRequest decision = state.DecisionRequests.Single(item => item.Rounds.Any(round => round.Id == decisionRoundId));
            RequireWaitingRound(decision, decision.Rounds.Single(round => round.Id == decisionRoundId).Number);
            db.Attachments.Remove(attachment);
            decision.ChangeAttachments();
            activity.Record(task, onReview);
            return;
        }

        db.Attachments.Remove(attachment);
        activity.Record(task, new ActivityChange(ActivityKind.AttachmentRemoved, From: attachment.Name));
    }

    /// <summary>Saves <paramref name="attachment" /> in <paramref name="place" /> once the caller may still add to it.</summary>
    private async Task<long> AttachAsync(AttachmentPlace place, Attachment attachment, CancellationToken cancellationToken)
    {
        Attachment? saved = null;
        await changes.ChangeTasksAsync([place.TaskId], async () =>
        {
            Spot spot = await RequirePlaceAsync(place, cancellationToken);
            Attachment added = new()
            {
                TaskId = spot.Task.Id,
                Name = attachment.Name,
                Url = attachment.Url,
                StorageKey = attachment.StorageKey,
                Size = attachment.Size,
                IsDraft = place.IsForComment,
                AddedById = session.RequirePersonId(),
                AddedAt = clock.GetUtcNow(),
            };
            db.Attachments.Add(added);
            ActivityChange onReview = new(ActivityKind.ReviewAttachmentAdded, To: added.Name);
            if (spot is { Reviews: { } state, Deliverable: { } deliverable })
            {
                added.ReviewRound = deliverable.CurrentRound;
                await ChangeReviewRoundAsync(new RoundChange(new ReviewedTask(spot.Task, state), deliverable, onReview), cancellationToken);
            }
            else if (spot.Decision is { } decision)
            {
                added.DecisionRound = decision.CurrentRound;
                decision.ChangeAttachments();
                activity.Record(spot.Task, onReview);
            }
            else if (!place.IsForComment)
                activity.Record(spot.Task, new ActivityChange(ActivityKind.AttachmentAdded, To: added.Name));
            saved = added;
        }, cancellationToken);
        return saved!.Id;
    }

    /// <summary>What <paramref name="place" /> names, refused unless the caller may add to it.</summary>
    private async Task<Spot> RequirePlaceAsync(AttachmentPlace place, CancellationToken cancellationToken)
    {
        if (place.IsForComment)
            return new Spot(await tasks.RequireReadAsync(place.TaskId, cancellationToken));

        TaskItem task = await tasks.FindForChangeAsync(place.TaskId, cancellationToken);
        if (place.DeliverableId is null && place.DecisionRequestId is null)
            return new Spot(task);

        TaskReviewState state = await ReadOpenReviewsAsync(task, cancellationToken);
        if (place.DeliverableId is { } deliverableId)
        {
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = review.Deliverables.SingleOrDefault(item => item.Id == deliverableId) ?? throw new RefusedException(Refusal.UnknownDeliverable);
            RequireOpenRound(deliverable, place.Round);
            return new Spot(task, state, deliverable);
        }

        DecisionRequest decision = state.DecisionRequests.SingleOrDefault(item => item.Id == place.DecisionRequestId) ?? throw new RefusedException(Refusal.UnknownDecision);
        RequireWaitingRound(decision, place.Round);
        return new Spot(task, state, Decision: decision);
    }

    /// <summary>The reviews of an open task; a closed task's rounds keep what they hold.</summary>
    private async Task<TaskReviewState> ReadOpenReviewsAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskNotReviewed);

        return await reviews.FindStateAsync(task, cancellationToken);
    }

    /// <summary>Refuses unless the caller may change what the deliverable's round with <paramref name="number" /> holds.</summary>
    private void RequireOpenRound(Deliverable deliverable, int? number)
    {
        long personId = session.RequirePersonId();
        if (deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId))
            throw new RefusedException(Refusal.AuthorCannotReview);

        if (deliverable.IsOver || number != deliverable.CurrentRound.Number)
            throw new RefusedException(Refusal.ReviewRoundOver);
    }

    /// <summary>Refuses unless the caller may change what the request's waiting round with <paramref name="number" /> holds.</summary>
    private void RequireWaitingRound(DecisionRequest decision, int? number)
    {
        DecisionRound current = decision.CurrentRound;
        Refusal? refusal = (decision.IsWaiting && number == current.Number, current.DeciderId == session.RequirePersonId()) switch
        {
            (false, _) => Refusal.DecisionNotWaiting,
            (true, true) => Refusal.AuthorCannotDecide,
            (true, false) => null,
        };
        if (refusal is { } reason)
            throw new RefusedException(reason);
    }

    /// <summary>
    ///     Records the change to the attachments of the deliverable's current round: the Approves given on it become stale, the task takes
    ///     the status the review then comes to, and whoever is waited on anew is asked.
    /// </summary>
    private async Task ChangeReviewRoundAsync(RoundChange change, CancellationToken cancellationToken)
    {
        (ReviewedTask reviewed, Deliverable deliverable, ActivityChange entry) = change;
        (TaskItem task, TaskReviewState state) = reviewed;
        StatusMove before = new(state.Status, clock.GetUtcNow());
        HashSet<long> waited = deliverable.IsPending ? deliverable.WaitingOn.ToHashSet() : [];
        state.Work!.ChangeAttachments(deliverable);
        activity.Record(task, entry);
        activity.FollowReviewsFrom(reviewed, before);
        if (deliverable.IsPending)
            await notices.ProduceReviewRequestedAsync(task, deliverable.WaitingOn.Where(id => !waited.Contains(id)).ToList(), cancellationToken);
    }

    /// <summary>A change to the attachments of a deliverable's current round, and the history entry that records it.</summary>
    private readonly record struct RoundChange(ReviewedTask Reviewed, Deliverable Deliverable, ActivityChange Entry);

    /// <summary>A task, and the round of one of its reviews an attachment goes on, when it goes on one.</summary>
    private readonly record struct Spot(TaskItem Task, TaskReviewState? Reviews = null, Deliverable? Deliverable = null, DecisionRequest? Decision = null);
}
