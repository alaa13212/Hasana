using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class IntakeService(HasanaDbContext db, IWorkChanges changes, IVisibility visibility, ITaskAccess tasks, ITriageGate triage, IIntakeArrivals arrivals, IAutomaticFollowing following, ITaskReviews reviews, ICommentWriter comments, IActivityLog activity, INoticeProducer notices, ICurrentSession session, TimeProvider clock) : IIntakeService
{
    public async Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(long teamId, CancellationToken cancellationToken)
    {
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        TeamTree tree = new(teams.Select(team => team.ToNode()));
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);

        List<Team> shown = InTreeOrder(teams, teams.Single(team => team.Id == teamId)).ToList();
        long[] teamIds = shown.Select(team => team.Id).ToArray();
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<TaskItem> waiting = await db.Tasks.AsNoTracking().Where(scope.Tasks)
            .Where(task => task.AssigneeId == null && task.ClosedAt == null && task.AssigneeTeamId != null && teamIds.Contains(task.AssigneeTeamId.Value))
            .Include(task => task.Requester).Include(task => task.SuggestedAssignee)
            .OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        ILookup<long, TaskItem> byTeam = waiting.ToLookup(task => task.AssigneeTeamId!.Value);
        List<TaskItem> leftBehind = await db.TasksToReassign.AsNoTracking().Where(scope.Tasks)
            .Where(task => teamIds.Contains(task.AssigneeTeamId!.Value))
            .Include(task => task.Assignee)
            .OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        ILookup<long, ReassignmentRow> toReassign = leftBehind.ToLookup(task => task.AssigneeTeamId!.Value,
            task => new ReassignmentRow(task.Id, task.Name, task.Status, PersonSummary.From(task.Assignee!)));
        return shown.Select(team => new IntakeGroup(team.Id, team.Name, byTeam[team.Id].Select(RowOf).ToList(), toReassign[team.Id].ToList())).ToList();
    }

    public async Task AskRequesterAsync(AskRequesterForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            await RequireTriageAsync(task, cancellationToken);
            if (task.RequesterId is null)
                throw new RefusedException(Refusal.NoRequester);

            Comment question = await comments.AddAsync(new NewCommentForm { TaskId = task.Id, Body = form.Question }, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.AskedRequester));
            await notices.ProduceQuestionAsync(task, question, cancellationToken);
        }, cancellationToken);
    }

    public async Task DeclineAsync(DeclineForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            await RequireTriageAsync(task, cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.Declined, To: form.Reason.Trim()));
            await RejectAsync(task, cancellationToken);
            await notices.ProduceToRequesterAsync(task, NoticeKind.Declined, cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<OriginalChoice>> GetOriginalsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!await triage.MayTriageAsync(task, cancellationToken))
            return [];

        long teamId = task.AssigneeTeamId!.Value;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return await db.Tasks.Where(scope.Tasks)
            .Where(other => other.Id != taskId && other.ClosedAt == null
                                               && (other.ProjectId == task.ProjectId || other.Project.TeamId == teamId || other.AssigneeTeamId == teamId))
            .OrderByDescending(other => other.CreatedAt).ThenByDescending(other => other.Id)
            .Select(other => new OriginalChoice(other.Id, other.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task MergeAsync(MergeDuplicateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long originalId = form.OriginalId!.Value;
        await changes.ChangeTasksAsync([form.TaskId, originalId], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            await RequireTriageAsync(task, cancellationToken);
            if (originalId == task.Id)
                throw new RefusedException(Refusal.MergeIntoItself);

            TaskItem original = await tasks.RequireReadAsync(originalId, cancellationToken);
            if (original.Status == WorkStatus.Rejected)
                throw new RefusedException(Refusal.MergeIntoRejected);

            activity.Record(task, new ActivityChange(ActivityKind.MergedInto, To: original.Name, TargetId: original.Id));
            activity.Record(original, new ActivityChange(ActivityKind.MergedFrom, To: task.Name, TargetId: task.Id));
            await RejectAsync(task, cancellationToken);
            await notices.ProduceToRequesterAsync(task, NoticeKind.MergedAsDuplicate, cancellationToken);
        }, cancellationToken);
    }

    public async Task ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            await RequireTriageAsync(task, cancellationToken);
            if (teamId == task.AssigneeTeamId)
                throw new RefusedException(Refusal.AlreadyInThatIntake);

            if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
                throw new RefusedException(Refusal.UnknownTeam);

            await arrivals.SendAsync(task, new AssignmentPlacement(teamId), cancellationToken);
        }, cancellationToken);
    }

    public async Task ClaimAsync(long taskId, CancellationToken cancellationToken) =>
        await changes.ChangeTasksAsync([taskId], async () =>
        {
            await db.HoldPersonSharedAsync(session.RequirePersonId(), cancellationToken);
            TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
            RequireWaiting(task);
            if (!await triage.MayClaimAsync(task, cancellationToken))
                throw new RefusedException(Refusal.ClaimNotAllowed);

            long claimerId = session.RequirePersonId();
            activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: claimerId));
            await following.FollowAsync(task, claimerId, cancellationToken);
            task.Place(new AssignmentPlacement(task.AssigneeTeamId!.Value, claimerId));
        }, cancellationToken);

    /// <summary>Refuses unless the task waits in an Intake.</summary>
    private static void RequireWaiting(TaskItem task)
    {
        if (!task.IsInIntake)
            throw new RefusedException(Refusal.NotInIntake);
    }

    /// <summary>Refuses unless the task waits in an Intake the caller triages.</summary>
    private async Task RequireTriageAsync(TaskItem task, CancellationToken cancellationToken)
    {
        RequireWaiting(task);
        if (!await triage.MayTriageAsync(task, cancellationToken))
            throw new RefusedException(Refusal.TriageNotAllowed);
    }

    /// <summary>Makes the task Rejected, ending the round of a review of it and withdrawing its open Decision requests.</summary>
    private async Task RejectAsync(TaskItem task, CancellationToken cancellationToken)
    {
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        activity.MoveByHand(new ReviewedTask(task, state), new StatusMove(WorkStatus.Rejected, clock.GetUtcNow()));
    }

    private static IEnumerable<Team> InTreeOrder(List<Team> teams, Team top) =>
        teams.Where(team => team.ParentId == top.Id).SelectMany(child => InTreeOrder(teams, child)).Prepend(top);

    private static IntakeRow RowOf(TaskItem task) =>
        new(task.Id, task.Name, task.Status,
            task.Requester is null ? null : PersonSummary.From(task.Requester),
            task.SuggestedAssignee is null ? null : PersonSummary.From(task.SuggestedAssignee));
}
