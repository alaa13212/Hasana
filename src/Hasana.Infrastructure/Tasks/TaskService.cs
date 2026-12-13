using Hasana.Application.Attachments;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Positions;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskService(HasanaDbContext db, ITaskAccess tasks, ITaskFacets facets, IActivityLog activity, INoticeProducer notices, ICurrentSession session, IProjectAccess access, IVisibility visibility, IAssignmentGate assignments, IIntakeArrivals arrivals, ITriageGate triage, ITaskReviews reviews, IHandOffs handOffs, IAutomaticFollowing following, IRichText richText, TimeProvider clock) : ITaskService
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
        List<SectionView> subtasks = await ReadSubtasksAsync(taskId, readable, cancellationToken);
        IReadOnlyList<PersonSummary> followers = await facets.ReadFollowersAsync(task.Id, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await facets.ReadHomesAsync(task.Id, cancellationToken);
        bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
        return new TaskDetail(task.Id, task.ProjectId, homes.FirstOrDefault(home => home.ProjectId == task.ProjectId)?.ProjectName, task.ParentId, task.Name, task.Description,
            await richText.RenderAsync(task.Description, cancellationToken), task.Status,
            canChange, subtasks,
            SummaryOf(task.Assignee), await assignments.MayAssignAsync(task.AssigningTeamId, cancellationToken),
            homes, await facets.ReadFieldsAsync(task.Id, homes, cancellationToken),
            await facets.ReadTagsAsync(task.Id, homes, cancellationToken), followers, followers.Any(follower => follower.Id == session.RequirePersonId()),
            isReadThroughProject && scope.CanWorkOnProjects,
            task.AssigneeTeam is null ? null : new AssigneeTeam(task.AssigneeTeam.Id, task.AssigneeTeam.Name),
            SummaryOf(task.Requester), SummaryOf(task.SuggestedAssignee), AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()) && !task.IsClosed,
            await reviews.ReadAsync(task, canChange, cancellationToken),
            new TriageRights(await triage.MayTriageAsync(task, cancellationToken), await triage.MayClaimAsync(task, cancellationToken)),
            task.HandOffs.Count == 0 ? null : task.RequestChain().Select(PersonSummary.From).ToList(), SummaryOf(task.PersonBeforeAssignee()),
            await reviews.ReadDecisionsAsync(task, canChange, cancellationToken),
            await ReadAttachmentsAsync(taskId, canChange, cancellationToken),
            await db.TasksToReassign.AnyAsync(item => item.Id == taskId, cancellationToken));
    }

    public async Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        long addedId = 0;
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            if (form.SectionId is { } sectionId && !await db.Sections.AnyAsync(section => section.Id == sectionId && section.ProjectId == form.ProjectId, cancellationToken))
                throw new RefusedException(Refusal.UnknownSection);

            int position = await TaskPositions.NextInSectionAsync(db.TaskHomes, new SectionKey(form.ProjectId, form.SectionId), cancellationToken);
            TaskItem added = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), CreatedAt = clock.GetUtcNow() };
            added.Homes.Add(new TaskHome { ProjectId = form.ProjectId, SectionId = form.SectionId, Position = position });
            db.Tasks.Add(added);
            activity.Record(added, new ActivityChange(ActivityKind.Created));
            await db.SaveChangesAsync(cancellationToken);
            addedId = added.Id;
        });
        return addedId;
    }

    public async Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long addedId = 0;
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem parent = await tasks.FindForChangeAsync(form.ParentId, cancellationToken);
            SubtaskSectionKey section = new(parent.Id, form.SectionId);
            await RequireSubtaskSectionAsync(section, cancellationToken);
            int position = await TaskPositions.NextSubtaskAsync(db.Tasks, section, cancellationToken);
            List<long> above = await db.TaskAncestors.Where(item => item.TaskId == parent.Id).Select(item => item.AncestorId).ToListAsync(cancellationToken);
            TaskItem added = new()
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
            await db.SaveChangesAsync(cancellationToken);
            addedId = added.Id;
        });
        return addedId;
    }

    public async Task EditTaskAsync(TaskEditForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        string name = form.Name.Trim();
        if (name != task.Name)
            activity.Record(task, new ActivityChange(ActivityKind.Renamed, task.Name, name));

        string previous = task.Description;
        task.Name = name;
        task.Description = form.Description;
        if (task.Description != previous)
        {
            activity.Record(task, new ActivityChange(ActivityKind.DescriptionChanged));
            await notices.ProduceDescriptionMentionsAsync(task, previous, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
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
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            if (form.Status == task.Status)
                return;

            if (state.Work is not null && form.Status.IsSetByReview())
                throw new RefusedException(Refusal.StatusSetByReview);

            if (form.Status is WorkStatus.Done or WorkStatus.Approved && state.IsHeldByDecision)
                throw new RefusedException(Refusal.RequiredDecisionOpen);

            activity.MoveByHand(new ReviewedTask(task, state), new StatusMove(form.Status, clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            AssignmentPlacement placement = await KeepWaitingUnlessTriagedAsync(task, await assignments.PlaceAsync(task.AssigningTeamId, form, cancellationToken), cancellationToken);
            if (task.IsClosed && (placement.AssigneeId is null || placement.TeamId != task.AssigningTeamId))
                throw new RefusedException(Refusal.ClosedTaskNotSentToTeam);

            if (placement.AssigneeId is { } assigneeId)
            {
                await handOffs.RecordAsync(task, placement, cancellationToken);
                if (assigneeId != task.AssigneeId)
                {
                    activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId));
                    await following.FollowAsync(task, assigneeId, cancellationToken);
                    await notices.ProduceAssignedAsync(task, assigneeId, cancellationToken);
                }

                task.Place(placement);
            }
            else
                await arrivals.SendAsync(task, placement, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task HandOffAsync(SendToTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            if (!AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()))
                throw new RefusedException(Refusal.NotTheAssignee);

            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotHandedOff);

            if (teamId == task.AssigneeTeamId)
                throw new RefusedException(Refusal.AlreadyInThatTeam);

            if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
                throw new RefusedException(Refusal.UnknownTeam);

            await arrivals.SendAsync(task, new AssignmentPlacement(teamId), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (task.IsInIntake && !await triage.MayTriageAsync(task, cancellationToken))
            return [];

        return await assignments.ListAssignableAsync(task.AssigningTeamId, cancellationToken);
    }

    public async Task<IReadOnlyList<TeamChoice>> GetDestinationsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()) && !await assignments.MayAssignAsync(task.AssigningTeamId, cancellationToken))
            return [];

        return await assignments.ListDestinationsAsync(cancellationToken);
    }

    public async Task ReturnTaskAsync(ReturnTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            if (!AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()))
                throw new RefusedException(Refusal.NotTheAssignee);

            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReturned);

            long teamId = task.AssigningTeamId;
            activity.Record(task, new ActivityChange(ActivityKind.ReturnedToIntake, To: form.Note.Trim(), TargetId: teamId));
            await notices.ProduceLandedAsync(task, teamId, cancellationToken);
            task.Place(new AssignmentPlacement(teamId));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken) =>
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem subtask = await tasks.FindForChangeAsync(form.SubtaskId, cancellationToken);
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

            await db.SaveChangesAsync(cancellationToken);
        });

    /// <summary>
    ///     The placement as it stands, save for an Intake item moved by someone who does not triage it: a person of another team is only
    ///     suggested to that team, and one of its own team is refused.
    /// </summary>
    private async Task<AssignmentPlacement> KeepWaitingUnlessTriagedAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        if (placement.AssigneeId is null || !task.IsInIntake || await triage.MayTriageAsync(task, cancellationToken))
            return placement;

        if (placement.TeamId == task.AssigneeTeamId)
            throw new RefusedException(Refusal.TriageNotAllowed);

        return new AssignmentPlacement(placement.TeamId, SuggestedAssigneeId: placement.AssigneeId);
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

    /// <summary>The <paramref name="readable" /> subtasks of a task by its sections, those in no section first.</summary>
    private async Task<List<SectionView>> ReadSubtasksAsync(long taskId, IQueryable<TaskItem> readable, CancellationToken cancellationToken)
    {
        List<SubtaskEntry> rows = await readable
            .Where(subtask => subtask.ParentId == taskId)
            .OrderBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id)
            .Select(subtask => new SubtaskEntry(subtask.SectionId, new TaskRow(subtask.Id, subtask.Name, subtask.Status, readable.Count(child => child.ParentId == subtask.Id),
                subtask.Assignee == null ? null : new PersonSummary(subtask.Assignee.Id, subtask.Assignee.Name, subtask.Assignee.Email), subtask.Review != null,
                db.TasksToReassign.Any(left => left.Id == subtask.Id))))
            .ToListAsync(cancellationToken);
        List<SubtaskSection> sections = await db.SubtaskSections.AsNoTracking()
            .Where(section => section.TaskId == taskId)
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
}
