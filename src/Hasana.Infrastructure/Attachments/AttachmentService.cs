using Hasana.Application.Attachments;
using Hasana.Application.Calendar;
using Hasana.Application.Extensions;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Forms;
using Hasana.Domain.Organisations;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.TaskTemplates;
using Hasana.Infrastructure.WizardRounds;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

internal sealed class AttachmentService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, IProjectAccess projects, ITaskTemplateAccess templates, ITextPictures textPictures, IProjectActivityLog projectActivity, IRecordedDecisionLog decisionHistory, ITaskReviews reviews, IWizardAnswerKeeper wizardAnswers, IAttachmentStorage storage, IUploadIntake intake, IJobQueue jobs, IActivityLog activity, IReviewFollowUp followUp, IExpectedMoves moves, INoticeProducer notices, IVisibility visibility, IWorkingCalendarService calendars, ICurrentSession session, UploadCeiling ceiling, TimeProvider clock) : IAttachmentService, IAttachmentContentService, IAttachmentAdding
{
    private const long BYTES_PER_MEGABYTE = 1024 * 1024;
    private const string SMALL_COPY_EXTENSION = ".webp";

    public async Task<long> GetSizeLimitAsync(CancellationToken cancellationToken)
    {
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        return organisation.AttachmentSizeLimitWithin(ceiling.Megabytes) * BYTES_PER_MEGABYTE;
    }

    public async Task<IReadOnlyDictionary<long, ScanState>> GetBlockedAsync(long[] attachmentIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.ReadableAttachments(scope).Where(attachment => attachmentIds.Contains(attachment.Id) && attachment.Scan != ScanState.Ready)
            .ToDictionaryAsync(attachment => attachment.Id, attachment => attachment.Scan, cancellationToken);
    }

    public Task<long> AddAsync(NewAttachment file, CancellationToken cancellationToken) => StoreAsync(file, null, cancellationToken);

    public Task<long> AddAsync(NewAttachment file, Func<Attachment, Task> follow, CancellationToken cancellationToken) => StoreAsync(file, follow, cancellationToken);

    public Task RequireAsync(AttachmentPlace place, CancellationToken cancellationToken) => RequirePlaceAsync(place, cancellationToken);

    public Task<long> AttachAsync(AttachmentPlace place, StoredFile file, CancellationToken cancellationToken) => AttachAsync(place, UploadOf(file), cancellationToken);

    public async Task<AttachmentRun> GetRunAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Attachment> files = db.ReadableAttachments(scope).AsNoTracking().Include(attachment => attachment.AddedBy).Where(attachment => attachment.Url == null);
        Attachment opened = await files.SingleOrDefaultAsync(attachment => attachment.Id == attachmentId, cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownAttachment);
        if (opened.IsDraft)
            return AttachmentRun.From(opened, [opened]);

        if (opened.IsTextPicture)
            return AttachmentRun.From(opened, await files.Where(TextOwner.Of(opened).HasPicture).Where(picture => picture.LeftTextAt == null || picture.Id == attachmentId).ToListAsync(cancellationToken));

        IQueryable<Attachment> run = opened.TaskId is { } taskId ? files.Where(attachment => attachment.TaskId == taskId && !attachment.IsDraft)
            : opened.TaskTemplateTaskId is { } templateTaskId ? files.Where(attachment => attachment.TaskTemplateTaskId == templateTaskId)
            : opened.PrivateNoteId is { } noteId ? files.Where(attachment => attachment.PrivateNoteId == noteId)
            : files.Where(attachment => attachment.ProjectId == opened.ProjectId && attachment.RecordedDecisionId == opened.RecordedDecisionId);
        return AttachmentRun.From(opened, await run.ToListAsync(cancellationToken));
    }

    public async Task<AttachmentContent?> OpenAsync(long attachmentId, bool isDownload, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Attachment? found = await db.FindOpenableFileAsync(scope, attachmentId, cancellationToken);
        if (found is null)
            return null;

        return await storage.FindContentAsync(found, isDownload ? AttachmentMedia.SavedOf(found.Name) : AttachmentMedia.Of(found.Name), cancellationToken);
    }

    public async Task<AttachmentContent?> OpenSmallCopyAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        if (await db.FindOpenableFileAsync(scope, attachmentId, cancellationToken) is not { HasSmallCopy: true, StorageKey: { } key } found)
            return null;

        string name = Path.ChangeExtension(found.Name, SMALL_COPY_EXTENSION);
        AttachmentMedia media = AttachmentMedia.Of(name);
        string disposition = name.ToContentDisposition(media.Display);
        AttachmentSourceBase? source = await storage.FindAsync(new AttachmentDownload(key.ToSmallCopyKey(), media.ContentType, disposition), cancellationToken);
        return source is null ? null : new AttachmentContent(media, disposition, source);
    }

    public async Task<long> AddLinkAsync(NewLinkForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.Place.IsUnsentOnTask || form.Place.IsTextPicture || form.Place.FormId is not null || form.Place.TaskTemplateId is not null || form.Place.PrivateNoteId is not null)
            throw new RefusedException(Refusal.UnknownAttachment);

        return await AttachAsync(form.Place, new Upload(form.ToLink()), cancellationToken);
    }

    public async Task RemoveAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope readable = await visibility.GetScopeAsync(cancellationToken);
        AttachmentHolder holder = await db.ReadableAttachments(readable).Where(attachment => attachment.Id == attachmentId && !attachment.IsTextPicture).Select(AttachmentHolder.Of)
                                      .SingleOrDefaultAsync(cancellationToken)
                                  ?? throw new RefusedException(Refusal.UnknownAttachment);
        Func<Task> removeFromTask = async () =>
        {
            ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
            Attachment attachment = await db.ReadableAttachments(scope).Include(item => item.Comment).Include(item => item.Answers).SingleOrDefaultAsync(item => item.Id == attachmentId, cancellationToken)
                                    ?? throw new RefusedException(Refusal.UnknownAttachment);
            if (holder.IsOfFormOrTemplate && !attachment.IsDraft || holder.NoteKeeperId is not null && attachment.PrivateNoteId is null)
                throw new RefusedException(Refusal.UnknownAttachment);

            await RemoveHeldAsync(attachment, cancellationToken);
            await moves.TakeBackAsync(attachment, cancellationToken);
            if (IsRemovedForGood(attachment) && attachment.StorageKey is { } key)
                await jobs.EnqueueAsync(new ReleaseAttachmentContent(key), cancellationToken);
        };
        await changes.ChangeAsCallerAsync(holder, holder.ProjectId is null ? removeFromTask : () => RemoveProjectAttachmentAsync(attachmentId, cancellationToken), cancellationToken);
    }

    /// <summary>Whether taking <paramref name="attachment" /> off deletes it, with nothing to restore: an upload not posted yet, or a file of a Private note.</summary>
    private static bool IsRemovedForGood(Attachment attachment) => attachment.IsDraft || attachment.PrivateNoteId is not null;

    /// <summary>Whether a file added in <paramref name="place" /> waits there for its comment, review request, answers, Task template or text.</summary>
    private static bool IsUnsentIn(AttachmentPlace place) => place.IsUnsentOnTask || place.IsTextPicture || (place.FormId ?? place.TaskTemplateId) is not null;

    /// <summary>Stores <paramref name="file" /> and attaches it with what <paramref name="follow" /> changes; the content is deleted when either fails.</summary>
    private async Task<long> StoreAsync(NewAttachment file, Func<Attachment, Task>? follow, CancellationToken cancellationToken)
    {
        await RequirePlaceAsync(file.Place, cancellationToken);
        if (file.Place.IsTextPicture && AttachmentMedia.Of(file.Name).Display != AttachmentDisplay.Image)
            throw new RefusedException(Refusal.TextTakesPicturesOnly);

        FileIntake upload = new(file.Name, file.Content, file.Length, await GetSizeLimitAsync(cancellationToken));
        return await intake.StoreAsync(new UploadBatch([upload], session.RequirePersonId()) { IsSentAtOnce = !IsUnsentIn(file.Place) }, stored => AttachAsync(file.Place, UploadOf(stored[0]) with { Follow = follow }, cancellationToken), cancellationToken);
    }

    /// <summary>Takes a Key resource off its project, or an attachment off its Recorded decision; the project's row is held.</summary>
    private async Task RemoveProjectAttachmentAsync(long attachmentId, CancellationToken cancellationToken)
    {
        Attachment attachment = await db.Attachments.SingleOrDefaultAsync(item => item.Id == attachmentId, cancellationToken)
                                ?? throw new RefusedException(Refusal.UnknownAttachment);
        attachment.Delete(session.RequirePersonId(), clock.GetUtcNow());
        if (attachment.RecordedDecisionId is { } decisionId)
            decisionHistory.Record(decisionId, RecordedDecisionChangeKind.AttachmentRemoved).AttachmentName = attachment.Name;
        else
            projectActivity.Record(attachment.ProjectId!.Value, new ProjectActivityChange(ProjectActivityKind.KeyResourceRemoved) { FromLabelOrName = attachment.Name });
    }

    /// <summary>Takes <paramref name="attachment" /> off the place it is on, once the caller may; its task's row is held.</summary>
    private async Task RemoveHeldAsync(Attachment attachment, CancellationToken cancellationToken)
    {
        if (attachment.Comment is { } comment)
        {
            if (comment.AuthorId != session.RequirePersonId())
                throw new RefusedException(Refusal.AttachmentChangeNotAllowed);

            if (!comment.Body.ParseMarkdown(cancellationToken).HasWordsBesides([attachment.Id]) && !await db.Attachments.AnyAsync(other => other.CommentId == comment.Id && other.Id != attachment.Id, cancellationToken))
                throw new RefusedException(Refusal.LastInComment);

            attachment.Delete(session.RequirePersonId(), clock.GetUtcNow());
            return;
        }

        if (IsRemovedForGood(attachment))
        {
            db.Attachments.Remove(attachment);
            return;
        }

        ActivityChange onTask = new(ActivityKind.AttachmentRemoved, From: attachment.Name);
        if (attachment.Answers is not null)
        {
            await wizardAnswers.TakeOffAsync(attachment, cancellationToken);
            activity.Record(await tasks.RequireReadAsync(attachment.TaskId!.Value, cancellationToken), onTask);
            return;
        }

        TaskItem task = await tasks.FindForChangeAsync(attachment.TaskId!.Value, cancellationToken);
        ActivityChange onReview = new(ActivityKind.ReviewAttachmentRemoved, From: attachment.Name);
        if (attachment.ReviewRoundId is { } roundId)
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            Deliverable deliverable = state.Work!.Deliverables.Single(item => item.Rounds.Any(round => round.Id == roundId));
            deliverable.CheckAttach(ViewerOf(task), deliverable.Rounds.Single(round => round.Id == roundId).Number)?.ToRefusal().Throw();
            attachment.Delete(session.RequirePersonId(), clock.GetUtcNow());
            await ChangeReviewRoundAsync(new RoundChange(new ReviewedTask(task, state), deliverable, onReview), cancellationToken);
            return;
        }

        if (attachment.DecisionRoundId is { } decisionRoundId)
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest decision = state.DecisionRequests.Single(item => item.Rounds.Any(round => round.Id == decisionRoundId));
            decision.CheckAttach(ViewerOf(task), decision.Rounds.Single(round => round.Id == decisionRoundId).Number)?.ToRefusal().Throw();
            attachment.Delete(session.RequirePersonId(), clock.GetUtcNow());
            decision.ChangeAttachments();
            activity.Record(task, onReview);
            return;
        }

        attachment.Delete(session.RequirePersonId(), clock.GetUtcNow());
        activity.Record(task, onTask);
    }

    private static Upload UploadOf(StoredFile file) => new(file.Attachment, RoundTitleOf(file.Whole));

    /// <summary>The title of the Wizard round that <paramref name="content" /> holds; null when it holds none.</summary>
    private static string? RoundTitleOf(byte[]? content) =>
        content?.ToText() is { } text && WizardFileReader.Read(text).Round is { } round ? round.Title.AsPlainName(TaskWizardRound.MAX_TITLE_LENGTH) : null;

    /// <summary>Saves the attachment of <paramref name="upload" /> in <paramref name="place" /> once the caller may still add to it.</summary>
    private async Task<long> AttachAsync(AttachmentPlace place, Upload upload, CancellationToken cancellationToken)
    {
        Attachment attachment = upload.Attachment;
        Attachment? saved = null;
        Func<Task> attach = async () =>
        {
            Spot spot = await RequirePlaceAsync(place, cancellationToken);
            DateTimeOffset now = clock.GetUtcNow();
            Attachment added = new()
            {
                TaskId = spot.Task?.Id,
                ProjectId = place.ProjectId,
                RecordedDecisionId = place.RecordedDecisionId,
                FormId = place.FormId,
                TaskTemplateId = place.TaskTemplateId,
                PrivateNoteId = place.PrivateNoteId,
                GoalId = place.GoalId,
                ProjectTemplateId = place.ProjectTemplateId,
                IsTextPicture = place.IsTextPicture,
                LeftTextAt = place.IsTextPicture ? now : null,
                Name = attachment.Name,
                Url = attachment.Url,
                StorageKey = attachment.StorageKey,
                Size = attachment.Size,
                Scan = attachment.StorageKey is null ? ScanState.Ready : intake.FirstScanState,
                IsDraft = place.IsUnsentOnTask || !place.IsTextPicture && (place.FormId ?? place.TaskTemplateId) is not null,
                AddedById = session.RequirePersonId(),
                AddedAt = now,
            };
            db.Attachments.Add(added);
            if (spot.Task is not null)
                await RecordOnTaskAsync(spot, upload with { Attachment = added }, cancellationToken);
            else if (place.RecordedDecisionId is { } decisionId)
                decisionHistory.Record(decisionId, RecordedDecisionChangeKind.AttachmentAdded).AttachmentName = added.Name;
            else if (place.ProjectId is { } keyResourceOf)
                projectActivity.Record(keyResourceOf, new ProjectActivityChange(ProjectActivityKind.KeyResourceAdded) { ToLabelOrName = added.Name });

            saved = added;
            await intake.FollowUpAsync(added, cancellationToken);
            if (upload.Follow is not { } follow)
                return;

            await changes.SaveSoFarAsync(cancellationToken);
            await follow(added);
        };
        await changes.ChangeAsCallerAsync(await FindHolderAsync(place, cancellationToken), attach, cancellationToken);

        return saved!.Id;
    }

    /// <summary>What holds an attachment added to <paramref name="place" />.</summary>
    private async Task<AttachmentHolder> FindHolderAsync(AttachmentPlace place, CancellationToken cancellationToken)
    {
        if (place.FormId is { } formId)
            return new AttachmentHolder(null, null, await db.Forms.Where(form => form.Id == formId).Select(form => (long?)form.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(await db.Forms.WhyNoneAsync(formId, cancellationToken)));

        if (place.TaskTemplateId is { } templateId)
        {
            return await db.TaskTemplates.Where(template => template.Id == templateId).Select(template => new AttachmentHolder(null, null, template.ProjectId, template.ProjectTemplateId))
                .SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownTaskTemplate);
        }

        if (place.PrivateNoteId is not null)
            return new AttachmentHolder(null, null, NoteKeeperId: session.RequirePersonId());

        if ((place.GoalId ?? place.ProjectTemplateId) is not null)
            return new AttachmentHolder(null, null, ProjectTemplateId: place.ProjectTemplateId, GoalId: place.GoalId);

        return new AttachmentHolder(place.ProjectId is null ? place.TaskId : null, place.ProjectId);
    }

    /// <summary>Puts the attachment of <paramref name="upload" /> on the round it is for, if any, and records it in the history of its task.</summary>
    private async Task RecordOnTaskAsync(Spot spot, Upload upload, CancellationToken cancellationToken)
    {
        Attachment added = upload.Attachment;
        TaskItem task = spot.Task!;
        ActivityChange onReview = new(ActivityKind.ReviewAttachmentAdded, To: added.Name);
        if (spot is { Reviews: { } state, Deliverable: { } deliverable })
        {
            added.ReviewRound = deliverable.CurrentRound;
            await ChangeReviewRoundAsync(new RoundChange(new ReviewedTask(task, state), deliverable, onReview), cancellationToken);
        }
        else if (spot.Decision is { } decision)
        {
            added.DecisionRound = decision.CurrentRound;
            decision.ChangeAttachments();
            activity.Record(task, onReview);
        }
        else if (!added.IsDraft)
        {
            activity.Record(task, upload.RoundTitle is { } title ? new ActivityChange(ActivityKind.WizardRoundAdded, To: title) : new ActivityChange(ActivityKind.AttachmentAdded, To: added.Name));
            if (spot.Expected is { } expected)
                await moves.HandOverAsync(expected, new HandedWork(added), cancellationToken);
        }
    }

    /// <summary>What <paramref name="place" /> names, refused unless the caller may add to it.</summary>
    private async Task<Spot> RequirePlaceAsync(AttachmentPlace place, CancellationToken cancellationToken)
    {
        if (place.ExpectedDeliverableId is not null && !place.IsOnTaskItself)
            throw new RefusedException(Refusal.UnknownAttachment);

        if (place.IsTextPicture)
        {
            await textPictures.RequirePlaceAsync(place, cancellationToken);
            return new Spot(null);
        }

        if ((place.FormId ?? place.TaskTemplateId ?? place.PrivateNoteId) is not null)
        {
            if (new[] { place.FormId, place.TaskTemplateId, place.PrivateNoteId }.Count(id => id is not null) > 1
                || place.TaskId != 0 || place.ProjectId is not null || place.RecordedDecisionId is not null || place.IsUnsentOnTask || place.DeliverableId is not null || place.DecisionRequestId is not null)
                throw new RefusedException(Refusal.UnknownAttachment);

            if (place.FormId is { } formId)
                await RequireFormAsync(formId, cancellationToken);
            else if (place.TaskTemplateId is { } templateId)
                await templates.RequireChangeAsync(templateId, cancellationToken);
            else
                await db.OwnPrivateNotes(session).AsNoTracking().RequireAsync(place.PrivateNoteId!.Value, cancellationToken);

            return new Spot(null);
        }

        if (place.ProjectId is { } projectId)
        {
            if (place.TaskId != 0 || place.IsUnsentOnTask || place.DeliverableId is not null || place.DecisionRequestId is not null)
                throw new RefusedException(Refusal.UnknownAttachment);

            await projects.RequireWorkOnProjectAsync(projectId, cancellationToken);
            if (place.RecordedDecisionId is { } decisionId && !await db.RecordedDecisions.AnyAsync(decision => decision.Id == decisionId && decision.ProjectId == projectId, cancellationToken))
                throw new RefusedException(Refusal.UnknownRecordedDecision);

            return new Spot(null);
        }

        if (place.RecordedDecisionId is not null)
            throw new RefusedException(Refusal.UnknownAttachment);

        if (place.IsForComment)
            return new Spot(await tasks.RequireReadAsync(place.TaskId, cancellationToken));

        TaskItem task = await tasks.FindForChangeAsync(place.TaskId, cancellationToken);
        if (place.ExpectedDeliverableId is { } expectedId)
            return new Spot(task, Expected: await moves.RequireMissingAsync(task, expectedId, cancellationToken));

        if (place.IsForReviewRequest || place.DeliverableId is null && place.DecisionRequestId is null)
            return new Spot(task);

        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        if (place.DeliverableId is { } deliverableId)
        {
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = review.Deliverables.SingleOrDefault(item => item.Id == deliverableId) ?? throw new RefusedException(Refusal.UnknownDeliverable);
            deliverable.CheckAttach(ViewerOf(task), place.Round)?.ToRefusal().Throw();
            return new Spot(task, state, deliverable);
        }

        DecisionRequest decision = state.DecisionRequests.SingleOrDefault(item => item.Id == place.DecisionRequestId) ?? throw new RefusedException(Refusal.UnknownDecision);
        decision.CheckAttach(ViewerOf(task), place.Round)?.ToRefusal().Throw();
        return new Spot(task, state, Decision: decision);
    }

    /// <summary>Refuses unless the Form with <paramref name="formId" /> takes answers and asks for files.</summary>
    private async Task RequireFormAsync(long formId, CancellationToken cancellationToken)
    {
        Form form = await db.Forms.FindOpenAsync(formId, cancellationToken);
        if (form.Questions.All(question => question.Kind != FormQuestionKind.Files))
            throw new RefusedException(Refusal.UnknownAttachment);
    }

    private ReviewViewer ViewerOf(TaskItem task) => new(session.RequirePersonId(), CanChange: true, task.IsClosed);

    /// <summary>
    ///     Records the change to the attachments of the deliverable's current round: the Approves given on it become stale, the task takes
    ///     the status the review then comes to, and whoever is waited on anew is told that the files changed.
    /// </summary>
    private async Task ChangeReviewRoundAsync(RoundChange change, CancellationToken cancellationToken)
    {
        (ReviewedTask reviewed, Deliverable deliverable, ActivityChange entry) = change;
        HashSet<long> waited = deliverable.IsPending ? deliverable.WaitingOn.ToHashSet() : [];
        RoundAttachmentChange changed = new(entry, await calendars.ReadCalendarAsync(clock, cancellationToken));
        ReviewTransition transition = reviewed.ChangeRoundAttachments(deliverable, changed);
        await followUp.ApplyAsync(reviewed.Task, transition, cancellationToken);
        if (deliverable.IsPending)
            await notices.ProduceReviewFilesChangedAsync(reviewed.Task, new ReviewAsk(deliverable.CurrentRound, deliverable.WaitingOn.Where(id => !waited.Contains(id)).ToList()), cancellationToken);
    }

    /// <summary>A change to the attachments of a deliverable's current round, and the history entry that records it.</summary>
    private readonly record struct RoundChange(ReviewedTask Reviewed, Deliverable Deliverable, ActivityChange Entry);

    /// <summary>A task, and the round of one of its reviews an attachment goes on, when it goes on one, or the Expected deliverable it is handed over as; no task for a Key resource, a Form, a Task template, a Private note or a Text picture.</summary>
    private readonly record struct Spot(TaskItem? Task, TaskReviewState? Reviews = null, Deliverable? Deliverable = null, DecisionRequest? Decision = null, ExpectedDeliverable? Expected = null);

    /// <summary>An attachment being added, with the title of the Wizard round it holds; null for none.</summary>
    private readonly record struct Upload(Attachment Attachment, string? RoundTitle = null)
    {
        /// <summary>What is changed together with adding it; null for nothing.</summary>
        public Func<Attachment, Task>? Follow { get; init; }
    }
}
