using Hasana.Application.Attachments;
using Hasana.Application.Calendar;
using Hasana.Application.People;
using Hasana.Application.Refusals;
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
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskService(
    HasanaDbContext db,
    IWorkChanges changes,
    ITaskAccess tasks,
    ITaskFacets facets,
    IActivityLog activity,
    INoticeProducer notices,
    ICurrentSession session,
    IVisibility visibility,
    ITaskHands hands,
    ITriageGate triage,
    ITaskReviews reviews,
    IRichText richText,
    ITeamRights rights,
    IWorkingCalendarService calendar,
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
        IQueryable<TaskItem> readable = db.Tasks.AsNoTracking().Where(scope.Tasks);
        bool isReadThroughProject = await db.Tasks.Where(scope.TasksThroughProjects).AnyAsync(item => item.Id == taskId, cancellationToken);
        CalendarSettings calendarSettings = await calendar.GetCalendarSettingsAsync(cancellationToken);
        WorkingCalendar workingCalendar = new(calendarSettings, clock);
        List<SectionView> subtasks = await ReadSubtasksAsync(new SubtaskQuery(taskId, readable, workingCalendar.Today), cancellationToken);
        IReadOnlyList<PersonSummary> followers = await facets.ReadFollowersAsync(task.Id, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await facets.ReadHomesAsync(task.Id, cancellationToken);
        bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
        long callerId = session.RequirePersonId();
        TeamRights teamRights = await rights.GetAsync(callerId, task.AssigningTeamId, cancellationToken);
        return new TaskDetail(task.Id, task.ProjectId, homes.FirstOrDefault(home => home.ProjectId == task.ProjectId)?.ProjectName, task.ParentId, task.Name, task.Description,
            await richText.RenderAsync(task.Description, cancellationToken), task.Status,
            canChange, subtasks,
            SummaryOf(task.Assignee), await hands.MayAssignAsync(task.AssigningTeamId, cancellationToken),
            homes, await facets.ReadFieldsAsync(task.Id, homes, cancellationToken),
            await facets.ReadTagsAsync(task.Id, homes, cancellationToken), followers, followers.Any(follower => follower.Id == callerId),
            isReadThroughProject && scope.CanWorkOnProjects,
            task.AssigneeTeam is null ? null : new AssigneeTeam(task.AssigneeTeam.Id, task.AssigneeTeam.Name),
            SummaryOf(task.Requester), SummaryOf(task.SuggestedAssignee), AssignmentRule.MayPassOn(task.AssigneeId, callerId) && !task.IsClosed,
            await reviews.ReadAsync(task, canChange, cancellationToken),
            new TriageRights(await triage.MayTriageAsync(task, cancellationToken), await triage.MayClaimAsync(task, cancellationToken)),
            task.HandOffs.Count == 0 ? null : task.RequestChain().Select(PersonSummary.From).ToList(), SummaryOf(task.PersonBeforeAssignee()),
            await reviews.ReadDecisionsAsync(task, canChange, cancellationToken),
            await ReadAttachmentsAsync(taskId, canChange, cancellationToken),
            await db.TasksToReassign.AnyAsync(item => item.Id == taskId, cancellationToken),
            task.RequestedDate, task.DueDate, task.OriginalDueDate, task.ManualPushCount,
            task.MayChangeRequestedDate(callerId, canChange),
            task.MayChangeDueDate(callerId, teamRights),
            !task.IsClosed && task.DueDate is { } due && workingCalendar.IsLate(due));
    }

    public async Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem? added = null;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            if (form.SectionId is { } sectionId && !await db.Sections.AnyAsync(section => section.Id == sectionId && section.ProjectId == form.ProjectId, cancellationToken))
                throw new RefusedException(Refusal.UnknownSection);

            int position = await TaskPositions.NextInSectionAsync(db.TaskHomes, new SectionKey(form.ProjectId, form.SectionId), cancellationToken);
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
            SubtaskSectionKey section = new(parent.Id, form.SectionId);
            await RequireSubtaskSectionAsync(section, cancellationToken);
            int position = await TaskPositions.NextSubtaskAsync(db.Tasks, section, cancellationToken);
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
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            string previous = task.Description;
            if (form.Description == previous)
                return;

            if (form.PreviousDescription != previous)
                throw new RefusedException(Refusal.DescriptionChanged);

            task.Description = form.Description;
            activity.Record(task, new ActivityChange(ActivityKind.DescriptionChanged));
            await notices.ProduceDescriptionMentionsAsync(task, previous, cancellationToken);
        }, cancellationToken);
    }

    public async Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken)
    {
        if (markdown.Length > TaskItem.MAX_DESCRIPTION_LENGTH)
            throw new RefusedException(Refusal.DescriptionTooLong);

        return await richText.RenderAsync(markdown, cancellationToken);
    }

    public async Task SetStatusAsync(TaskStatusForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            if (form.Status == task.Status)
                return;

            state.CheckManualStatus(form.Status).ThrowIfDenied();
            ReviewTransition transition = new ReviewedTask(task, state).SetStatusByHand(form.Status, clock.GetUtcNow());
            activity.Record(task, transition.Activity);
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

            await RequireSubtaskSectionAsync(new SubtaskSectionKey(parentId, form.SectionId), cancellationToken);
            long? from = subtask.SectionId;
            int fromPosition = subtask.Position;
            List<TaskItem> target = await SubtasksOfAsync(new SubtaskSectionKey(parentId, form.SectionId), subtask, cancellationToken);
            int unnamedPlace = from == form.SectionId ? target.Count(other => other.Position < fromPosition) : target.Count;
            target.Insert(target.PlaceFor(form, new NeighbourLookup<TaskItem>(other => other.Id, unnamedPlace)), subtask);
            subtask.SectionId = form.SectionId;
            PositionedList.Number(target);
            if (from != form.SectionId)
                PositionedList.Number(await SubtasksOfAsync(new SubtaskSectionKey(parentId, from), subtask, cancellationToken));

            if (from != form.SectionId || fromPosition != subtask.Position)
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
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskDatesNotChanged);

            TeamRights teamRights = await rights.GetAsync(session.RequirePersonId(), task.AssigningTeamId, cancellationToken);
            if (!task.MayChangeDueDate(session.RequirePersonId(), teamRights))
                throw new RefusedException(Refusal.DueDateNotAllowed);

            string? reason = await FormatReasonAsync(form, cancellationToken);
            if (form.DueDate == task.DueDate)
                return;

            DueDateChange change = task.ChangeDueDate(form.DueDate);
            activity.Record(task, new ActivityChange(ActivityKind.DueDateChanged, change.From.ToIsoDate(), change.To.ToIsoDate(), Reason: reason));
            await notices.ProduceDueDateChangeAsync(task, change, cancellationToken);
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

    private static PersonSummary? SummaryOf(Person? person) => person is null ? null : PersonSummary.From(person);

    /// <summary>The <paramref name="query" />'s readable subtasks of a task by its sections, those in no section first.</summary>
    private async Task<List<SectionView>> ReadSubtasksAsync(SubtaskQuery query, CancellationToken cancellationToken)
    {
        List<SubtaskEntry> rows = await query.Readable
            .Where(subtask => subtask.ParentId == query.TaskId)
            .OrderBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id)
            .Select(subtask => new SubtaskEntry(subtask.SectionId, new TaskRow(subtask.Id, subtask.Name, subtask.Status, query.Readable.Count(child => child.ParentId == subtask.Id),
                subtask.Assignee == null ? null : new PersonSummary(subtask.Assignee.Id, subtask.Assignee.Name, subtask.Assignee.Email), subtask.Review != null,
                db.TasksToReassign.Any(left => left.Id == subtask.Id),
                subtask.DueDate, subtask.OriginalDueDate, subtask.ManualPushCount,
                subtask.ClosedAt == null && subtask.DueDate != null && subtask.DueDate < query.Today)))
            .ToListAsync(cancellationToken);
        List<SubtaskSection> sections = await db.SubtaskSections.AsNoTracking()
            .Where(section => section.TaskId == query.TaskId)
            .OrderBy(section => section.Position)
            .ThenBy(section => section.Id)
            .ToListAsync(cancellationToken);
        ILookup<long?, TaskRow> bySection = rows.ToLookup(row => row.SectionId, row => row.Row);
        return
        [
            new SectionView(null, null, bySection[null].ToList()),
            .. sections.Select(section => new SectionView(section.Id, section.Name, bySection[section.Id].ToList())),
        ];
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

    private async Task RequireSubtaskSectionAsync(SubtaskSectionKey key, CancellationToken cancellationToken)
    {
        if (key.SectionId is { } id && !await db.SubtaskSections.AnyAsync(section => section.Id == id && section.TaskId == key.ParentId, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>The subtasks of a section other than <paramref name="except" />, in order.</summary>
    private async Task<List<TaskItem>> SubtasksOfAsync(SubtaskSectionKey key, TaskItem except, CancellationToken cancellationToken) =>
        await db.Tasks.Where(task => task.ParentId == key.ParentId && task.SectionId == key.SectionId && task.Id != except.Id)
            .OrderBy(task => task.Position).ThenBy(task => task.Id).ToListAsync(cancellationToken);

    /// <summary>A subtask row and the id of the section it sits in.</summary>
    private sealed record SubtaskEntry(long? SectionId, TaskRow Row);

    /// <summary>What reading a task's subtasks needs.</summary>
    private sealed record SubtaskQuery(long TaskId, IQueryable<TaskItem> Readable, DateOnly Today);
}
