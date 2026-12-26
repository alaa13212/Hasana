using Hasana.Application.Calendar;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class StatusUpdateService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess access,
    IVisibility visibility,
    IRichText richText,
    IMarkdownText markdownText,
    IProjectActivityLog activity,
    IProjectCompletion completion,
    INoticeProducer notices,
    IChangeActor actor,
    IWorkingCalendarService calendars,
    IMilestoneReader milestones,
    IGivenLikes likes,
    IDraftClearing drafts,
    TimeProvider clock) : IStatusUpdateService
{
    public async Task<StatusUpdateList> GetStatusUpdatesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        bool canEdit = await access.CanWorkAsync(project.TeamId, cancellationToken);
        IQueryable<StatusUpdate> newestFirst = db.StatusUpdates.AsNoTracking().Where(update => update.ProjectId == projectId).NewestFirst();
        StatusUpdate? latest = await newestFirst.Include(update => update.Author).FirstOrDefaultAsync(cancellationToken);
        List<StatusUpdateSummary> earlier = latest is null
            ? []
            : await newestFirst.Where(update => update.Id != latest.Id && update.PostedAt <= latest.PostedAt).Select(StatusUpdateSummary.FROM_STATUS_UPDATE).ToListAsync(cancellationToken);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        StatusMark? latestMark = latest is null ? null : new StatusMark(latest.PostedAt, latest.Value, latest.IsImported);
        return StatusUpdateList.From(project, new StatusUpdateListReadout(
            canEdit,
            latest is null ? null : await ViewAsync(latest, canEdit, cancellationToken),
            earlier,
            StatusSchedule.Of(project, calendar).OwingAfter(latestMark) is { IsLate: true }));
    }

    public async Task<StatusUpdateView> GetStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        StatusUpdate update = await db.StatusUpdates.AsNoTracking().Include(item => item.Author).Include(item => item.Project)
            .ReadableIn(scope).FindStatusUpdateAsync(statusUpdateId, cancellationToken);
        return await ViewAsync(update, await access.CanWorkAsync(update.Project.TeamId, cancellationToken), cancellationToken);
    }

    public async Task<ProgressSnapshot> GetProgressAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        return await CountProgressAsync(projectId, cancellationToken);
    }

    public async Task<long> PostAsync(NewStatusUpdateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        WrittenStatusUpdate<StatusUpdateValue> written = WrittenStatusUpdate<StatusUpdateValue>.Of(form, markdownText, cancellationToken);
        IReadOnlyList<MentionLink> mentioned = written.Mentions(cancellationToken);
        StatusUpdate posted = null!;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            if (project.Kind != ProjectKind.Delivery)
                throw new RefusedException(Refusal.StatusUpdateNeedsDeliveryProject);

            posted = new StatusUpdate
            {
                ProjectId = form.ProjectId,
                AuthorId = actor.RequirePersonId(),
                IsByAgent = actor.IsAgent,
                PostedAt = clock.GetUtcNow(),
                Progress = await CountProgressAsync(form.ProjectId, cancellationToken),
            };
            written.WriteTo(posted);
            db.StatusUpdates.Add(posted);
            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.StatusUpdatePosted) { ToLabelOrName = posted.Title });
            if (posted.Value == StatusUpdateValue.Complete)
                completion.Complete(project);
            else
                await completion.ReopenAsync(project, cancellationToken);

            await notices.ProduceStatusUpdateMentionsAsync(posted, mentioned, cancellationToken);
            if (!form.ShouldKeepDraft)
                await drafts.ClearAsync(DraftPlace.OfStatusUpdate(form.ProjectId), cancellationToken);
        }, cancellationToken);
        return posted.Id;
    }

    public async Task EditAsync(StatusUpdateEditForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(await FindProjectIdAsync(form.StatusUpdateId, cancellationToken), cancellationToken);
        WrittenStatusUpdate<StatusUpdateValue> written = WrittenStatusUpdate<StatusUpdateValue>.Of(form, markdownText, cancellationToken);
        WrittenStatusUpdate<StatusUpdateValue> seen = WrittenStatusUpdate<StatusUpdateValue>.Seen(form.Previous, markdownText, cancellationToken);
        IReadOnlyList<MentionLink> mentioned = written.Mentions(cancellationToken).Except(seen.Mentions(cancellationToken)).ToList();
        await ChangeAsync(form.StatusUpdateId, async update =>
        {
            if (written.IsIn(update))
                return;

            if (!seen.IsIn(update))
                throw new RefusedException(Refusal.StatusUpdateChanged);

            written.WriteTo(update);
            update.IsEdited = true;
            await ReopenUnlessLatestIsCompleteAsync(update.ProjectId, deletedId: null, cancellationToken);
            await notices.ProduceStatusUpdateMentionsAsync(update, mentioned, cancellationToken);
        }, cancellationToken);
    }

    public async Task<StatusCadenceView> GetCadenceAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        return StatusCadenceView.From(project, await access.CanWorkAsync(project.TeamId, cancellationToken));
    }

    public async Task SetCadenceAsync(StatusCadenceForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            if (project.Kind != ProjectKind.Delivery)
                throw new RefusedException(Refusal.StatusUpdateNeedsDeliveryProject);

            if (project.StatusCadence == form.Cadence)
                return;

            StatusOwing? owing = StatusSchedule.Of(project, calendar).OwingAfter(await ReadLatestMarkAsync(form.ProjectId, cancellationToken));
            project.StatusLateCarriedFor = form.Cadence != StatusCadence.Off && owing is { IsLate: true, DueDate: var dueDate } ? dueDate : null;
            activity.Record(form.ProjectId, new ProjectActivityChange(ProjectActivityKind.StatusCadenceChanged) { FromCadence = project.StatusCadence, ToCadence = form.Cadence });
            project.StatusCadence = form.Cadence;
            project.StatusCadenceSetAt = clock.GetUtcNow();
        }, cancellationToken);
    }

    public Task DeleteAsync(long statusUpdateId, CancellationToken cancellationToken) =>
        ChangeAsync(statusUpdateId, async update =>
        {
            activity.Record(update.ProjectId, new ProjectActivityChange(ProjectActivityKind.StatusUpdateDeleted) { FromLabelOrName = update.Title });
            db.StatusUpdates.Remove(update);
            await ReopenUnlessLatestIsCompleteAsync(update.ProjectId, update.Id, cancellationToken);
        }, cancellationToken);

    /// <summary>
    ///     Reopens a project completed in Hasana whose latest Status update, once an edit or the deletion of the one with the id <paramref name="deletedId" /> is in, is not a Complete one. A project
    ///     completed in Asana stays completed.
    /// </summary>
    private async Task ReopenUnlessLatestIsCompleteAsync(long projectId, long? deletedId, CancellationToken cancellationToken)
    {
        Project project = await db.Projects.SingleAsync(item => item.Id == projectId, cancellationToken);
        if (project is not { IsCompleted: true, CompletedById: not null })
            return;

        StatusUpdate? latest = await db.StatusUpdates.Where(item => item.ProjectId == projectId && item.Id != deletedId)
            .NewestFirst().FirstOrDefaultAsync(cancellationToken);
        if (latest?.Value != StatusUpdateValue.Complete)
            await completion.ReopenAsync(project, cancellationToken);
    }

    private async Task<StatusUpdateView> ViewAsync(StatusUpdate update, bool canEdit, CancellationToken cancellationToken)
    {
        StatusUpdateReading reading = new(canEdit, await likes.ReadOfStatusUpdateAsync(update.Id, cancellationToken));
        return StatusUpdateView.From(update, await richText.ReadOutAsync(update, reading, cancellationToken));
    }

    /// <summary>The project of the Status update with <paramref name="statusUpdateId" />; refuses with <see cref="Refusal.UnknownStatusUpdate" /> unless the caller may read it.</summary>
    private async Task<long> FindProjectIdAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return (await db.StatusUpdates.AsNoTracking().ReadableIn(scope).FindStatusUpdateAsync(statusUpdateId, cancellationToken)).ProjectId;
    }

    private async Task ChangeAsync(long statusUpdateId, Func<StatusUpdate, Task> decide, CancellationToken cancellationToken)
    {
        await changes.ChangeProjectAsync(await FindProjectIdAsync(statusUpdateId, cancellationToken), async () =>
        {
            StatusUpdate update = await db.StatusUpdates.FindStatusUpdateAsync(statusUpdateId, cancellationToken);
            await decide(update);
        }, cancellationToken);
    }

    private async Task<ProgressSnapshot> CountProgressAsync(long projectId, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        IQueryable<TaskItem> counted = db.TopLevelTasksOf(projectId);
        int total = await counted.CountAsync(cancellationToken);
        int completed = await counted.CountAsync(task => task.ClosedAt != null, cancellationToken);
        IQueryable<long> late = db.TasksLateOn(calendar.Today).Select(task => task.Id);
        int lateCount = await counted.CountAsync(task => late.Contains(task.Id), cancellationToken);
        MilestoneCount owned = await milestones.CountAsync(projectId, cancellationToken);
        return new ProgressSnapshot(total, completed, owned.Count, owned.ReachedCount, lateCount);
    }

    /// <summary>When the newest Status update of the project with <paramref name="projectId" /> was posted and what it said, as saved; null for none.</summary>
    private Task<StatusMark?> ReadLatestMarkAsync(long projectId, CancellationToken cancellationToken) =>
        db.StatusUpdates.AsNoTracking().Where(update => update.ProjectId == projectId).NewestFirst()
            .Select(update => (StatusMark?)new StatusMark(update.PostedAt, update.Value, update.IsImported))
            .FirstOrDefaultAsync(cancellationToken);
}
