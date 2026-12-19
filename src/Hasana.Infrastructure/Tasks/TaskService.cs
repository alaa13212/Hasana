using Hasana.Application.Attachments;
using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Sections;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskAccess tasks,
    ITaskFacets facets,
    IActivityLog activity,
    IReviewFollowUp followUp,
    IDescriptionHistory descriptions,
    IDraftClearing drafts,
    INoticeProducer notices,
    IMentionFollowing following,
    IMentionRelating relating,
    ICurrentSession session,
    IVisibility visibility,
    ITaskHands hands,
    ITriageGate triage,
    ITaskReviews reviews,
    IPullRequests pullRequests,
    IRichText richText,
    IMarkdownText markdownText,
    ITeamRights rights,
    IWorkingCalendarService calendar,
    ITaskRows taskRows,
    IDeletionRights deletionRights,
    IRelatedTaskViews relatedTasks,
    TimeProvider clock) : ITaskService
{
    public async Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        await db.Entry(task).Reference(item => item.Assignee).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.AssigneeTeam).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.Requester).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.SuggestedAssignee).LoadAsync(cancellationToken);
        await db.HandOffs.Include(handOff => handOff.Person).Where(handOff => handOff.TaskId == taskId).LoadAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        bool isReadThroughProject = await db.Tasks.Where(scope.TasksThroughProjects).AnyAsync(item => item.Id == taskId, cancellationToken);
        WorkingCalendar workingCalendar = await calendar.ReadCalendarAsync(clock, cancellationToken);
        List<SectionView> subtasks = await ReadSubtasksAsync(taskId, new TaskRowsReader(scope, workingCalendar.Today), cancellationToken);
        IReadOnlyList<PersonSummary> followers = await facets.ReadFollowersAsync(task.Id, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await facets.ReadHomesAsync(task.Id, cancellationToken);
        bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
        long callerId = session.RequirePersonId();
        TeamRights teamRights = await rights.GetAsync(callerId, task.AssigningTeamId, cancellationToken);
        WorkReviewView? review = await reviews.ReadAsync(task, canChange, cancellationToken);
        if (!task.IsClosed && review is not null && review.Deliverables.Any(deliverable => deliverable.PullRequest is not null))
            await pullRequests.RequestRefreshAsync(task.Id, cancellationToken);

        IReadOnlyList<DecisionRequestView> decisions = await reviews.ReadDecisionsAsync(task, canChange, cancellationToken);
        DueDatePause? pause = task.IsClosed ? null : await db.OpenDueDatePauses.AsNoTracking().SingleOrDefaultAsync(item => item.TaskId == taskId, cancellationToken);
        return new TaskDetail(task.Id, task.ProjectId, homes.FirstOrDefault(home => home.ProjectId == task.ProjectId)?.ProjectName, task.ParentId, task.Name,
            canChange ? await richText.NameForEditingAsync(task.Description, cancellationToken) : string.Empty,
            await richText.RenderAsync(task.Description, cancellationToken), task.Status,
            canChange, subtasks,
            SummaryOf(task.Assignee), await hands.MayAssignAsync(task.AssigningTeamId, cancellationToken),
            homes, await facets.ReadFieldsAsync(task.Id, homes, cancellationToken),
            await facets.ReadTagsAsync(task.Id, homes, cancellationToken), followers, followers.Any(follower => follower.Id == callerId),
            isReadThroughProject && scope.CanWorkOnProjects,
            await facets.ReadDependenciesAsync(taskId, canChange, cancellationToken),
            task.AssigneeTeam is null ? null : new AssigneeTeam(task.AssigneeTeam.Id, task.AssigneeTeam.Name),
            SummaryOf(task.Requester), SummaryOf(task.SuggestedAssignee), AssignmentRule.MayPassOn(task.AssigneeId, callerId) && !task.IsClosed,
            review,
            new TriageRights(await triage.MayTriageAsync(task, cancellationToken), await triage.MayClaimAsync(task, cancellationToken)),
            task.HandOffs.Count == 0 ? null : task.RequestChain().Select(PersonSummary.From).ToList(), SummaryOf(task.PersonBeforeAssignee()),
            decisions,
            await ReadAttachmentsAsync(taskId, canChange, cancellationToken),
            await db.TasksToReassign.AnyAsync(item => item.Id == taskId, cancellationToken),
            task.RequestedDate, task.DueDate, task.OriginalDueDate, task.ManualPushCount,
            task.MayChangeRequestedDate(callerId, canChange),
            task.MayChangeDueDate(callerId, teamRights),
            pause is null && !task.IsClosed && task.DueDate is { } due && workingCalendar.IsLate(due),
            await deletionRights.MayDeleteTaskAsync(task, cancellationToken),
            pause is null ? null : DuePauseView.From(new DuePauseFacts(pause.PausedAt, pause.LateDays, review, decisions, workingCalendar)),
            task.PendingTypeName, canChange ? task.Description : string.Empty, task.StartDate,
            task.CanHaveStartDate && task.MayChangeDueDate(callerId, teamRights),
            await relatedTasks.ReadAsync(taskId, canChange, cancellationToken),
            task.Repeat is { } repeat ? RepeatView.From(repeat) : null, task.MayChangeRepeat(callerId, canChange) && (task.Repeat is not null || task.CanHaveRepeat),
            task.IsInIntake && await db.IsRepeatCopyAsync(taskId, cancellationToken));
    }

    public async Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem? added = null;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            OrderedSections<Section, TaskHome> sections = db.SectionsOfProject(form.ProjectId);
            await sections.RequireAsync(form.SectionId, cancellationToken);
            int position = await sections.NextPlaceAsync(form.SectionId, cancellationToken);
            added = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), CreatedAt = clock.GetUtcNow() };
            added.Homes.Add(new TaskHome { ProjectId = form.ProjectId, SectionId = form.SectionId, Position = position });
            db.Tasks.Add(added);
            activity.Record(added, new ActivityChange(ActivityKind.Created));
        }, cancellationToken);
        return added!.Id;
    }

    public async Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem? added = null;
        await changes.ChangeTaskUnderParentsAsync(form.ParentId, async parent =>
        {
            OrderedSections<SubtaskSection, TaskItem> sections = db.SectionsOfTask(parent.Id);
            await sections.RequireAsync(form.SectionId, cancellationToken);
            int position = await sections.NextPlaceAsync(form.SectionId, cancellationToken);
            List<long> above = await db.TaskAncestors.Where(item => item.TaskId == parent.Id).Select(item => item.AncestorId).ToListAsync(cancellationToken);
            added = new()
            {
                ProjectId = parent.ProjectId,
                ParentId = parent.Id,
                SectionId = form.SectionId,
                Name = form.Name.Trim(),
                Position = position,
                CreatedAt = clock.GetUtcNow(),
                Ancestors = above.Append(parent.Id).Select(id => new TaskAncestor { AncestorId = id }).ToList(),
            };
            db.Tasks.Add(added);
            activity.Record(added, new ActivityChange(ActivityKind.Created));
            activity.Record(parent, new ActivityChange(ActivityKind.SubtaskAdded, To: added.Name, TargetId: added.Id));
        }, cancellationToken);
        return added!.Id;
    }

    public async Task RenameTaskAsync(TaskRenameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, task =>
        {
            string name = form.Name.Trim();
            if (name != task.Name)
                activity.Record(task, new ActivityChange(ActivityKind.Renamed, task.Name, name));

            task.Name = name;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task DescribeTaskAsync(TaskDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText);
        string seen = StoredText.Of(form.PreviousDescription, markdownText).Value;
        long[] held = [form.TaskId, .. description.Value.Mentions().Except(seen.Mentions()).IdsOf(MentionKind.Task)];
        await changes.ChangeTasksAsync(held, async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            string previous = task.Description;
            await drafts.ClearAsync(task.Id, DraftKind.Description, cancellationToken);
            if (description.Value == previous)
                return;

            if (seen != previous)
                throw new RefusedException(Refusal.DescriptionChanged);

            task.Describe(description);
            await descriptions.RecordAsync(new DescriptionEdit(task, previous, description.Value), cancellationToken);
            List<MentionLink> added = description.Value.Mentions().Except(previous.Mentions()).ToList();
            await following.FollowMentionedPeopleAsync(task.Id, added, cancellationToken);
            await notices.ProduceDescriptionMentionsAsync(task, previous, cancellationToken);
            await relating.RelateMentionedTasksAsync(task.Id, added, cancellationToken);
        }, cancellationToken);
    }

    public async Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken)
    {
        StoredText stored = TextLimit.OF_DESCRIPTION.Store(markdown, markdownText);
        return await richText.RenderAsync(stored.Value, cancellationToken);
    }

    public async Task SetStatusAsync(TaskStatusForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            if (form.Status == task.Status)
                return;

            ReviewedTask reviewed = new(task, state);
            reviewed.CheckManualStatus(form.Status).ThrowIfDenied();
            ReviewTransition transition = reviewed.SetStatusByHand(form.Status, clock.GetUtcNow());
            await followUp.ApplyAsync(task, transition, cancellationToken);
            if (task.Status == WorkStatus.Rejected && state.Work is { HasOpenRejection: true })
                await notices.ProduceToRequesterAsync(task, NoticeKind.ClosedAsRejected, cancellationToken);
        }, cancellationToken);
    }

    public Task AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.Assign(form), cancellationToken);

    public Task HandOffAsync(SendToTeamForm form, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.HandOff(form), cancellationToken);

    public async Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (task.IsInIntake && !await triage.MayTriageAsync(task, cancellationToken))
            return [];

        return await hands.ListAssignableAsync(task.AssigningTeamId, cancellationToken);
    }

    public async Task<IReadOnlyList<TeamChoice>> GetDestinationsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()) && !await hands.MayAssignAsync(task.AssigningTeamId, cancellationToken))
            return [];

        return await hands.ListDestinationsAsync(cancellationToken);
    }

    public Task ReturnTaskAsync(ReturnTaskForm form, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.Return(form), cancellationToken);

    public async Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskUnderParentsAsync(form.SubtaskId, async subtask =>
        {
            if (subtask.ParentId is not { } parentId)
                throw new RefusedException(Refusal.UnknownTask);

            long? from = subtask.SectionId;
            if (await db.SectionsOfTask(parentId).MoveAsync(subtask, form, cancellationToken))
                await RecordMoveAsync(subtask, from, cancellationToken);
        }, cancellationToken);

    public async Task SetRequestedDateAsync(TaskDateForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

            bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
            if (!task.MayChangeRequestedDate(session.RequirePersonId(), canChange))
                throw new RefusedException(Refusal.RequestedDateNotAllowed);

            if (form.Date == task.RequestedDate)
                return;

            activity.Record(task, new ActivityChange(ActivityKind.RequestedDateChanged, task.RequestedDate.ToIsoDate(), form.Date.ToIsoDate()));
            task.RequestedDate = form.Date;
        }, cancellationToken);

    public async Task ChangeDueDateAsync(ChangeDueDateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            await RequireMayChangeDatesAsync(task, cancellationToken);

            string? reason = await FormatReasonAsync(form, cancellationToken);
            if (form.DueDate == task.DueDate)
                return;

            DueDateChange change = task.ChangeDueDate(form.DueDate);
            activity.Record(task, new ActivityChange(ActivityKind.DueDateChanged, change.From.ToIsoDate(), change.To.ToIsoDate(), Reason: reason));
            activity.RecordStartMoved(task, change.Start);
            activity.RecordRepeatStopped(task, change);
            await followUp.NoteDueDateChangedAsync(task, cancellationToken);
            await notices.ProduceDueDateChangeAsync(task, change, cancellationToken);
        }, cancellationToken);
    }

    public async Task ChangeStartDateAsync(TaskDateForm form, CancellationToken cancellationToken) =>
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            await RequireMayChangeDatesAsync(task, cancellationToken);

            if (form.Date is not { } start)
            {
                RecordStartChange(task, null);
                return;
            }

            if (task.IsInIntake)
                throw new RefusedException(Refusal.StartDateNotInIntake);

            if (!task.CanHaveStartDate)
                throw new RefusedException(Refusal.StartDateNeedsDueDate);

            if (task.IsStartAfterDue(start))
                throw new RefusedException(Refusal.StartDateAfterDueDate);

            RecordStartChange(task, start);
        }, cancellationToken);

    public async Task ChangeRepeatAsync(RepeatForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskUnderParentsAsReaderAsync(form.TaskId, async task =>
        {
            long callerId = session.RequirePersonId();
            if (!task.MayChangeRepeat(callerId, await tasks.CanChangeAsync(task, cancellationToken)))
                throw new RefusedException(Refusal.ProjectChangeNotAllowed);

            if (form.Pattern is not { } pattern)
            {
                StopRepeat(task);
                return;
            }

            if (task.IsClosed)
                throw new RefusedException(Refusal.RepeatOnClosedTask);

            if (task.DueDate is not { } due)
                throw new RefusedException(Refusal.RepeatNeedsDueDate);

            if (await IsAboveOrBelowRepeatAsync(task.Id, cancellationToken))
                throw new RefusedException(Refusal.RepeatAboveOrBelow);

            if (task.Repeat is { } current && current.IsSamePattern(pattern))
                return;

            activity.Record(task, new ActivityChange(ActivityKind.RepeatChanged, task.Repeat?.Kind.ToString(), pattern.Kind.ToString()));
            Repeat chosen = Repeat.Start(pattern, due);
            chosen.StartedById = task.Repeat is { } before ? before.StartedById : callerId;
            task.Repeat = chosen;
        }, cancellationToken);
    }

    /// <summary>The attachments on the task and on its comments, as the caller, who may change the task when <paramref name="canChange" />, sees them.</summary>
    private async Task<IReadOnlyList<AttachmentView>> ReadAttachmentsAsync(long taskId, bool canChange, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Attachment> attachments = await db.ReadableAttachments(scope).AsNoTracking()
            .Include(attachment => attachment.AddedBy).Include(attachment => attachment.Comment)
            .Where(attachment => attachment.TaskId == taskId && !attachment.IsDraft && attachment.ReviewRoundId == null && attachment.DecisionRoundId == null)
            .ToListAsync(cancellationToken);
        long me = session.RequirePersonId();
        return attachments.ToViews(attachment => attachment.Comment is { } comment ? comment.AuthorId == me : canChange);
    }

    private void StopRepeat(TaskItem task)
    {
        if (task.Repeat is null)
            return;

        activity.Record(task, new ActivityChange(ActivityKind.RepeatStopped));
        task.Repeat = null;
    }

    /// <summary>Whether a task above or below the task with <paramref name="taskId" /> repeats.</summary>
    private Task<bool> IsAboveOrBelowRepeatAsync(long taskId, CancellationToken cancellationToken) =>
        db.Tasks.AnyAsync(other => other.Repeat != null && (db.TaskAncestors.Any(link => link.TaskId == taskId && link.AncestorId == other.Id)
                                                            || db.TaskAncestors.Any(link => link.TaskId == other.Id && link.AncestorId == taskId)), cancellationToken);

    private void RecordStartChange(TaskItem task, DateOnly? start)
    {
        if (start == task.StartDate)
            return;

        activity.Record(task, ActivityChange.StartDateMoved(new DateMove(task.StartDate, start)));
        task.StartDate = start;
    }

    private async Task RequireMayChangeDatesAsync(TaskItem task, CancellationToken cancellationToken)
    {
        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

        TeamRights teamRights = await rights.GetAsync(session.RequirePersonId(), task.AssigningTeamId, cancellationToken);
        if (!task.MayChangeDueDate(session.RequirePersonId(), teamRights))
            throw new RefusedException(Refusal.DueDateNotAllowed);
    }

    private static PersonSummary? SummaryOf(Person? person) => person is null ? null : PersonSummary.From(person);

    /// <summary>The readable subtasks of a task by its sections, those in no section first.</summary>
    private async Task<List<SectionView>> ReadSubtasksAsync(long taskId, TaskRowsReader reader, CancellationToken cancellationToken)
    {
        List<TaskRowsSection> sections = await db.SubtaskSections.AsNoTracking()
            .Where(section => section.TaskId == taskId)
            .OrderBy(section => section.Position)
            .ThenBy(section => section.Id)
            .Select(section => new TaskRowsSection(section.Id, section.Name))
            .ToListAsync(cancellationToken);
        IOrderedQueryable<TaskItem> subtasks = db.Tasks.AsNoTracking()
            .Where(subtask => subtask.ParentId == taskId)
            .OrderBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id);
        return await taskRows.ReadAsync(new TaskRowsSource<TaskItem>(reader, subtasks, subtask => subtask, subtask => subtask.SectionId), sections, cancellationToken);
    }

    private async Task<string?> FormatReasonAsync(ChangeDueDateForm form, CancellationToken cancellationToken)
    {
        string? preset = string.IsNullOrWhiteSpace(form.ReasonPreset) ? null : form.ReasonPreset.Trim();
        string? text = string.IsNullOrWhiteSpace(form.ReasonText) ? null : form.ReasonText.Trim();
        if (preset is not null && !OrganisationSettings.OTHER_REASON_NAMES.Contains(preset, StringComparer.OrdinalIgnoreCase))
        {
            string[] presets = await db.Organisations.AsNoTracking().Select(organisation => organisation.DueDateReasonPresets).SingleAsync(cancellationToken);
            if (!presets.Contains(preset, StringComparer.Ordinal))
                throw new RefusedException(Refusal.UnknownDueDateReasonPreset);
        }

        if (preset is null)
            return text;

        if (text is null)
            return preset;

        string combined = $"{preset}: {text}";
        return combined.Length <= TaskActivity.MAX_VALUE_LENGTH ? combined : combined[..TaskActivity.MAX_VALUE_LENGTH];
    }

    /// <summary>Records on the parent a subtask's move from the section <paramref name="from" />, or within it.</summary>
    private async Task RecordMoveAsync(TaskItem subtask, long? from, CancellationToken cancellationToken)
    {
        TaskItem parent = await tasks.RequireReadAsync(subtask.ParentId!.Value, cancellationToken);
        if (from == subtask.SectionId)
        {
            activity.Record(parent, new ActivityChange(ActivityKind.SubtaskMoved, To: subtask.Name, TargetId: subtask.Id));
            return;
        }

        string? section = subtask.SectionId is { } sectionId
            ? await db.SubtaskSections.Where(item => item.Id == sectionId).Select(item => item.Name).SingleOrDefaultAsync(cancellationToken)
              ?? throw new RefusedException(Refusal.UnknownSection)
            : null;
        activity.Record(parent, new ActivityChange(ActivityKind.SubtaskSectioned, From: subtask.Name, To: section, TargetId: subtask.Id));
    }
}
