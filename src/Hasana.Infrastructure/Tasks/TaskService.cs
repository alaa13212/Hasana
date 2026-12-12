using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskService(HasanaDbContext db, ITaskAccess tasks, ITaskFacets facets, IActivityLog activity, INoticeProducer notices, ICurrentSession session, IProjectAccess access, IVisibility visibility, IAssignmentGate assignments, ITaskReviews reviews, IRichText richText, TimeProvider clock) : ITaskService
{
    public async Task<TaskDetail> GetTaskAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        await db.Entry(task).Reference(item => item.Assignee).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.AssigneeTeam).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.Requester).LoadAsync(cancellationToken);
        await db.Entry(task).Reference(item => item.SuggestedAssignee).LoadAsync(cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.AsNoTracking().Where(scope.Tasks);
        bool isReadThroughProject = await db.Tasks.Where(scope.TasksThroughProjects).AnyAsync(item => item.Id == taskId, cancellationToken);
        List<TaskRow> subtasks = await readable
            .Where(subtask => subtask.ParentId == taskId)
            .OrderBy(subtask => subtask.Position)
            .ThenBy(subtask => subtask.Id)
            .Select(subtask => new TaskRow(subtask.Id, subtask.Name, subtask.Status, readable.Count(child => child.ParentId == subtask.Id),
                subtask.Assignee == null ? null : new PersonSummary(subtask.Assignee.Id, subtask.Assignee.Name, subtask.Assignee.Email), subtask.Review != null))
            .ToListAsync(cancellationToken);
        IReadOnlyList<PersonSummary> followers = await facets.ReadFollowersAsync(task.Id, cancellationToken);
        IReadOnlyList<TaskHomeView> homes = await facets.ReadHomesAsync(await db.ReadTopLevelTaskIdAsync(task, cancellationToken), cancellationToken);
        bool canChange = await tasks.CanChangeAsync(task, cancellationToken);
        return new TaskDetail(task.Id, task.ProjectId, homes.FirstOrDefault(home => home.ProjectId == task.ProjectId)?.ProjectName, task.ParentId, task.Name, task.Description,
            await richText.RenderAsync(task.Description, cancellationToken), task.Status,
            canChange, subtasks,
            SummaryOf(task.Assignee), await assignments.MayAssignAsync(task.AssigningTeamId, cancellationToken),
            homes, await facets.ReadFieldsAsync(task.Id, homes, cancellationToken),
            await facets.ReadTagsAsync(task.Id, homes, cancellationToken), followers, followers.Any(follower => follower.Id == session.RequirePersonId()),
            isReadThroughProject && scope.CanWorkOnProjects,
            task.AssigneeTeam is null ? null : new AssigneeTeam(task.AssigneeTeam.Id, task.AssigneeTeam.Name),
            SummaryOf(task.Requester), SummaryOf(task.SuggestedAssignee), AssignmentRule.MayReturn(task.AssigneeId, session.RequirePersonId()) && !task.IsClosed,
            await reviews.ReadAsync(task, canChange, cancellationToken));
    }

    public async Task<long> QuickAddAsync(QuickAddForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        if (form.SectionId is { } sectionId && !await db.Sections.AnyAsync(section => section.Id == sectionId && section.ProjectId == form.ProjectId, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);

        int position = await TaskPositions.NextInSectionAsync(db.TaskHomes, new SectionKey(form.ProjectId, form.SectionId), cancellationToken);
        TaskItem added = new() { ProjectId = form.ProjectId, Name = form.Name.Trim(), CreatedAt = clock.GetUtcNow() };
        added.Homes.Add(new TaskHome { ProjectId = form.ProjectId, SectionId = form.SectionId, Position = position });
        db.Tasks.Add(added);
        activity.Record(added, new ActivityChange(ActivityKind.Created));
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
    }

    public async Task<long> AddSubtaskAsync(NewSubtaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem parent = await tasks.FindForChangeAsync(form.ParentId, cancellationToken);
        int position = await TaskPositions.NextSubtaskAsync(db.Tasks, parent.Id, cancellationToken);
        TaskItem added = new() { ProjectId = parent.ProjectId, ParentId = parent.Id, Name = form.Name.Trim(), Position = position, CreatedAt = clock.GetUtcNow() };
        db.Tasks.Add(added);
        activity.Record(added, new ActivityChange(ActivityKind.Created));
        activity.Record(parent, new ActivityChange(ActivityKind.SubtaskAdded, To: added.Name, TargetId: added.Id));
        await db.SaveChangesAsync(cancellationToken);
        return added.Id;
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
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            WorkReview? review = await reviews.FindAsync(task.Id, cancellationToken);
            await db.Entry(task).ReloadAsync(cancellationToken);
            if (form.Status == task.Status)
                return;

            DateTimeOffset now = clock.GetUtcNow();
            if (review is not null)
            {
                if (form.Status.IsSetByReview())
                    throw new RefusedException(Refusal.StatusSetByReview);

                review.SetByHand(form.Status, now);
            }

            activity.MoveStatus(task, new StatusMove(form.Status, now));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task AssignTaskAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        AssignmentPlacement placement = await assignments.PlaceAsync(task.AssigningTeamId, form, cancellationToken);
        if (placement.AssigneeId is { } assigneeId)
        {
            if (assigneeId != task.AssigneeId)
            {
                activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId));
                await notices.ProduceAssignedAsync(task, assigneeId, cancellationToken);
            }
        }
        else
        {
            bool isLanding = task.AssigneeTeamId != placement.TeamId || task.AssigneeId is not null;
            if (!isLanding && task.SuggestedAssigneeId == placement.SuggestedAssigneeId)
                return;

            task.RequesterId ??= session.RequirePersonId();
            string teamName = await db.Teams.Where(team => team.Id == placement.TeamId).Select(team => team.Name).SingleAsync(cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.AssignedToTeam, To: teamName, TargetId: placement.TeamId));
            if (isLanding)
                await notices.ProduceLandedAsync(task, placement.TeamId, cancellationToken);
        }

        task.Place(placement);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PersonSummary>> GetAssignableAsync(long taskId, CancellationToken cancellationToken) =>
        await assignments.ListAssignableAsync((await tasks.RequireReadAsync(taskId, cancellationToken)).AssigningTeamId, cancellationToken);

    public async Task<IReadOnlyList<TeamChoice>> GetDestinationsAsync(long taskId, CancellationToken cancellationToken) =>
        await assignments.ListDestinationsAsync((await tasks.RequireReadAsync(taskId, cancellationToken)).AssigningTeamId, cancellationToken);

    public async Task ReturnTaskAsync(ReturnTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
        if (!AssignmentRule.MayReturn(task.AssigneeId, session.RequirePersonId()))
            throw new RefusedException(Refusal.NotTheAssignee);

        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskNotReturned);

        long teamId = task.AssigningTeamId;
        activity.Record(task, new ActivityChange(ActivityKind.ReturnedToIntake, To: form.Note.Trim(), TargetId: teamId));
        await notices.ProduceLandedAsync(task, teamId, cancellationToken);
        task.Place(new AssignmentPlacement(teamId));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task MoveSubtaskAsync(MoveSubtaskForm form, CancellationToken cancellationToken)
    {
        TaskItem subtask = await tasks.FindForChangeAsync(form.SubtaskId, cancellationToken);
        if (subtask.ParentId is not { } parentId)
            throw new RefusedException(Refusal.UnknownTask);

        List<TaskItem> siblings = await db.Tasks.Where(task => task.ParentId == parentId).OrderBy(task => task.Position).ThenBy(task => task.Id).ToListAsync(cancellationToken);
        int from = siblings.IndexOf(subtask);
        int to = Math.Clamp(from + form.Places, 0, siblings.Count - 1);
        if (to != from)
            activity.Record(await tasks.RequireReadAsync(parentId, cancellationToken), new ActivityChange(ActivityKind.SubtaskMoved, To: subtask.Name, TargetId: subtask.Id));

        siblings.Remove(subtask);
        siblings.Insert(to, subtask);
        for (int index = 0; index < siblings.Count; index++)
            siblings[index].Position = index + 1;

        await db.SaveChangesAsync(cancellationToken);
    }

    private static PersonSummary? SummaryOf(Person? person) => person is null ? null : PersonSummary.From(person);
}
