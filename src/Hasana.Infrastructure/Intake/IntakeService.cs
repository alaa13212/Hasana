using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Intake;

internal sealed class IntakeService(
    HasanaDbContext db,
    IWorkChanges changes,
    IVisibility visibility,
    ITaskAccess tasks,
    ITriageGate triage,
    ITaskHands hands,
    ITaskReviews reviews,
    ICommentWriter comments,
    IActivityLog activity,
    IReviewFollowUp followUp,
    INoticeProducer notices,
    IWorkingCalendarService calendars,
    ITeamRights rights,
    ICurrentSession session,
    ITaskFiltering filtering,
    TimeProvider clock) : IIntakeService
{
    public async Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(IntakeQuery query, CancellationToken cancellationToken)
    {
        long teamId = query.TeamId;
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        TeamTree tree = new(teams.Select(team => team.ToNode()));
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);

        List<Team> shown = InTreeOrder(teams, teams.Single(team => team.Id == teamId)).ToList();
        long[] teamIds = shown.Select(team => team.Id).ToArray();
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> waitingTasks = db.Tasks.AsNoTracking().Where(scope.Tasks)
            .Where(task => task.AssigneeId == null && task.ClosedAt == null && task.AssigneeTeamId != null && teamIds.Contains(task.AssigneeTeamId.Value));
        if (await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken) is { } passes)
            waitingTasks = waitingTasks.Where(passes);

        List<TaskItem> waiting = await Sorted(waitingTasks, query).Include(task => task.Requester).Include(task => task.SuggestedAssignee).ToListAsync(cancellationToken);
        ILookup<long, TaskItem> byTeam = waiting.ToLookup(task => task.AssigneeTeamId!.Value);
        List<TaskItem> leftBehind = await db.TasksToReassign.AsNoTracking().Where(scope.Tasks)
            .Where(task => teamIds.Contains(task.AssigneeTeamId!.Value))
            .Include(task => task.Assignee)
            .OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        ILookup<long, ReassignmentRow> toReassign = leftBehind.ToLookup(task => task.AssigneeTeamId!.Value,
            task => new ReassignmentRow(task.Id, task.Name, task.Status, PersonSummary.From(task.Assignee!), task.PendingTypeName));
        TeamLoads loads = await ReadTeamLoadsAsync(shown, calendar, cancellationToken);
        return shown.Select(team => new IntakeGroup(
            team.Id,
            team.Name,
            byTeam[team.Id].Select(task => RowOf(task, task.IsPastTriageTarget(calendar, team.TriageTargetWorkingDays))).ToList(),
            toReassign[team.Id].ToList(),
            loads.ByTeam.GetValueOrDefault(team.Id, []),
            loads.ByTeam.ContainsKey(team.Id) ? loads.MemberCapacity : 0)).ToList();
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
            long asker = session.RequirePersonId();
            task.QuestionAskedById = task.RequesterId == asker ? null : asker;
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

    public Task ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.Forward(form), cancellationToken);

    public Task ClaimAsync(long taskId, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.Claim(taskId), cancellationToken);

    /// <summary>Refuses unless the task waits in an Intake.</summary>
    private static void RequireWaiting(TaskItem task)
    {
        if (!task.IsInIntake)
            throw new RefusedException(Refusal.NotInIntake);
    }

    /// <summary>Refuses unless the task waits in an Intake the caller triages.</summary>
    private static IQueryable<TaskItem> Sorted(IQueryable<TaskItem> tasks, IntakeQuery query)
    {
        IOrderedQueryable<TaskItem> ordered = (query.Sort, query.IsSortDescending) switch
        {
            (TaskSort.DueDate, false) => tasks.OrderBy(task => task.DueDate == null).ThenBy(task => task.DueDate),
            (TaskSort.DueDate, true) => tasks.OrderBy(task => task.DueDate == null).ThenByDescending(task => task.DueDate),
            (TaskSort.OriginalDueDate, false) => tasks.OrderBy(task => task.OriginalDueDate == null).ThenBy(task => task.OriginalDueDate),
            (TaskSort.OriginalDueDate, true) => tasks.OrderBy(task => task.OriginalDueDate == null).ThenByDescending(task => task.OriginalDueDate),
            (TaskSort.ManualPushCount, false) => tasks.OrderByDescending(task => task.ManualPushCount),
            (TaskSort.ManualPushCount, true) => tasks.OrderBy(task => task.ManualPushCount),
            (_, true) => tasks.OrderByDescending(task => task.CreatedAt).ThenByDescending(task => task.Id),
            _ => tasks.OrderBy(task => task.CreatedAt),
        };
        return ordered.ThenBy(task => task.CreatedAt).ThenBy(task => task.Id);
    }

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
        ReviewTransition transition = new ReviewedTask(task, state).SetStatusByHand(WorkStatus.Rejected, clock.GetUtcNow());
        await followUp.ApplyAsync(task, transition, cancellationToken);
    }

    private async Task<TeamLoads> ReadTeamLoadsAsync(IReadOnlyList<Team> shown, WorkingCalendar calendar, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        List<long> triagedTeams = [];
        foreach (Team team in shown)
        {
            if (TriageRule.MayTriage(await rights.GetAsync(callerId, team.Id, cancellationToken)))
                triagedTeams.Add(team.Id);
        }

        if (triagedTeams.Count == 0)
            return new TeamLoads([], 0);

        int memberCapacity = await db.Organisations.AsNoTracking().Select(organisation => organisation.MemberCapacity).SingleAsync(cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking()
            .Include(membership => membership.Person)
            .Where(membership => triagedTeams.Contains(membership.TeamId) && membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        long[] memberIds = memberships.Select(membership => membership.PersonId).Distinct().ToArray();
        Dictionary<long, TaskLoadCounts> taskCounts = memberIds.Length == 0 ? [] : await ReadTaskCountsAsync(memberIds, calendar.LastWorkingDayOfWeek(), cancellationToken);
        Dictionary<long, int> waitingReviews = memberIds.Length == 0 ? [] : await ReadWaitingReviewsAsync(memberIds, cancellationToken);
        Dictionary<long, IReadOnlyList<MemberLoad>> byTeam = triagedTeams.ToDictionary(
            teamId => teamId,
            teamId => (IReadOnlyList<MemberLoad>)memberships
                .Where(membership => membership.TeamId == teamId)
                .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(membership => membership.PersonId)
                .Select(membership =>
                {
                    TaskLoadCounts counts = taskCounts.GetValueOrDefault(membership.PersonId, new TaskLoadCounts(membership.PersonId, 0, 0, 0));
                    return new MemberLoad(PersonSummary.From(membership.Person), counts.OpenTasks, counts.DueThisWeek, counts.InReview, waitingReviews.GetValueOrDefault(membership.PersonId));
                })
                .ToList());
        return new TeamLoads(byTeam, memberCapacity);
    }

    private async Task<Dictionary<long, TaskLoadCounts>> ReadTaskCountsAsync(long[] memberIds, DateOnly weekEnd, CancellationToken cancellationToken) =>
        await db.Tasks.AsNoTracking()
            .Where(task => task.ClosedAt == null && task.AssigneeId != null && memberIds.Contains(task.AssigneeId.Value))
            .GroupBy(task => task.AssigneeId!.Value)
            .Select(group => new TaskLoadCounts(
                group.Key,
                group.Count(),
                group.Count(task => task.DueDate != null && task.DueDate <= weekEnd),
                group.Count(task => task.Status == WorkStatus.InReview || task.Status == WorkStatus.AwaitingDecision)))
            .ToDictionaryAsync(counts => counts.PersonId, cancellationToken);

    private async Task<Dictionary<long, int>> ReadWaitingReviewsAsync(long[] memberIds, CancellationToken cancellationToken)
    {
        Dictionary<long, int> waiting = [];
        List<Deliverable> deliverables = await db.Deliverables.AsNoTracking()
            .Include(deliverable => deliverable.Reviewers)
            .Include(deliverable => deliverable.Rounds)
            .ThenInclude(round => round.Verdicts)
            .Where(deliverable => deliverable.Review.Task.ClosedAt == null
                                  && deliverable.Reviewers.Any(reviewer => memberIds.Contains(reviewer.PersonId))
                                  && deliverable.Rounds.Any(round => round.EndedAt == null))
            .ToListAsync(cancellationToken);
        foreach (Deliverable deliverable in deliverables.Where(item => item.IsPending))
        {
            foreach (long reviewerId in deliverable.WaitingOn)
                waiting[reviewerId] = waiting.GetValueOrDefault(reviewerId) + 1;
        }

        List<DecisionRequest> decisions = await db.DecisionRequests.AsNoTracking()
            .Include(decision => decision.Rounds)
            .Where(decision => decision.Task.ClosedAt == null
                               && decision.Rounds.Any(round => round.EndedAt == null && round.Outcome == null
                                                               && round.DeciderId != null && memberIds.Contains(round.DeciderId.Value)))
            .ToListAsync(cancellationToken);
        foreach (DecisionRequest decision in decisions.Where(item => item.IsWaiting))
        {
            long deciderId = decision.CurrentRound.DeciderId!.Value;
            waiting[deciderId] = waiting.GetValueOrDefault(deciderId) + 1;
        }

        return waiting;
    }

    private static IEnumerable<Team> InTreeOrder(List<Team> teams, Team top) =>
        teams.Where(team => team.ParentId == top.Id).SelectMany(child => InTreeOrder(teams, child)).Prepend(top);

    private static IntakeRow RowOf(TaskItem task, bool isPastTriageTarget) =>
        new(task.Id, task.Name, task.Status,
            task.Requester is null ? null : PersonSummary.From(task.Requester),
            task.SuggestedAssignee is null ? null : PersonSummary.From(task.SuggestedAssignee),
            task.RequestedDate,
            isPastTriageTarget, task.PendingTypeName);

    private sealed record TaskLoadCounts(long PersonId, int OpenTasks, int DueThisWeek, int InReview);

    private sealed record TeamLoads(Dictionary<long, IReadOnlyList<MemberLoad>> ByTeam, int MemberCapacity);
}
