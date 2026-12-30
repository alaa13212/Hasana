using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Comments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Dependencies;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.People;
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
    IRelatedTaskLinks relatedTasks,
    IGivenLikes likes,
    ITaskStatuses statuses,
    INoticeProducer notices,
    IWorkingCalendarService calendars,
    ITeamRights rights,
    ICurrentSession session,
    IChangeActor actor,
    ITaskFiltering filtering,
    IDependencyLinks dependencies,
    IMemberLoadReader memberLoads,
    TimeProvider clock) : IIntakeService
{
    private static readonly TaskSortKeys<TaskItem, DateTimeOffset> WAITING_ORDER = new(task => task, task => task.CreatedAt, task => task.Id);

    public async Task<IReadOnlyList<IntakeGroup>> GetIntakeAsync(IntakeQuery query, CancellationToken cancellationToken)
    {
        long teamId = query.TeamId;
        TeamSubtree subtree = await db.ReadTeamSubtreeAsync(teamId, cancellationToken);
        IReadOnlyList<Team> shown = subtree.Teams;
        long[] teamIds = subtree.Ids;
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> waitingTasks = db.Tasks.AsNoTracking().Where(scope.Tasks).Where(TaskItem.IS_IN_INTAKE)
            .Where(task => teamIds.Contains(task.AssigneeTeamId!.Value));
        if (await filtering.CompileAsync(new FilterRequest(query.Where, scope), cancellationToken) is { } passes)
            waitingTasks = waitingTasks.Where(passes);

        List<TaskItem> waiting = await WAITING_ORDER.Order(waitingTasks, new TaskSortOrder(query.Sort, query.IsSortDescending)).Include(task => task.Requester).Include(task => task.SuggestedAssignee).ToListAsync(cancellationToken);
        IReadOnlyDictionary<long, string> returnNotes = await db.ReadReturnNotesAsync(waiting.Select(task => task.Id).ToArray(), cancellationToken);
        ILookup<long, TaskItem> byTeam = waiting.ToLookup(task => task.AssigneeTeamId!.Value);
        List<TaskItem> leftBehind = await db.TasksToReassign.AsNoTracking().Where(scope.Tasks)
            .Where(task => teamIds.Contains(task.AssigneeTeamId!.Value))
            .Include(task => task.Assignee)
            .OrderBy(task => task.CreatedAt).ThenBy(task => task.Id)
            .ToListAsync(cancellationToken);
        ILookup<long, ReassignmentRow> toReassign = leftBehind.ToLookup(task => task.AssigneeTeamId!.Value, ReassignmentRow.From);
        Dictionary<long, int> hiddenCounts = await CountHiddenAsync(teamIds, scope, cancellationToken);
        TeamLoads loads = await ReadTeamLoadsAsync(shown, calendar, cancellationToken);
        return shown.Select(team => IntakeGroup.From(team, new IntakeGroupReadout(
            byTeam[team.Id].Select(task => IntakeRow.From(task, new IntakeRowReadout(task.IsPastTriageTarget(calendar, team.TriageTargetWorkingDays), returnNotes.GetValueOrDefault(task.Id)))).ToList(),
            toReassign[team.Id].ToList(),
            loads.ByTeam.GetValueOrDefault(team.Id, []),
            loads.ByTeam.ContainsKey(team.Id) ? loads.MemberCapacity : 0)
        {
            IsTriagedByReader = loads.ByTeam.ContainsKey(team.Id),
            HiddenCount = hiddenCounts.GetValueOrDefault(team.Id),
        })).ToList();
    }

    public async Task AskRequesterAsync(AskRequesterForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        WrittenComment comment = await comments.ReadAsync(new NewCommentForm { TaskId = form.TaskId, Body = form.Question }, cancellationToken);
        await changes.ChangeTasksAsync(comment.TasksToHold, async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            await RequireTriageAsync(task, cancellationToken);
            if (task.RequesterId is null)
                throw new RefusedException(Refusal.NoRequester);

            Comment question = await comments.AddAsync(comment, cancellationToken);
            await changes.SaveSoFarAsync(cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.AskedRequester));
            task.QuestionAsker = actor.PersonId is { } askerId ? new QuestionAsker(task.RequesterId == askerId ? null : askerId, null) : new QuestionAsker(null, task.AssigneeTeamId);
            await notices.ProduceQuestionAsync(task, question, cancellationToken);
        }, cancellationToken);
    }

    public async Task<StatusChangeResult> DeclineAsync(DeclineForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StatusChangeResult result = StatusChangeResult.NONE;
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            await RequireTriageAsync(task, cancellationToken);
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            result = await statuses.SetByHandAsync(new StatusByHand(task, state, WorkStatus.Rejected) { DeclineReason = form.Reason.Trim(), IsNoticeHeld = form.IsNoticeHeld }, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public async Task<IReadOnlyList<SearchSuggestion>> FindOriginalsAsync(LinkableQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        TaskItem task = await tasks.RequireReadAsync(query.TaskId, cancellationToken);
        if (!await triage.MayTriageAsync(task, cancellationToken))
            return [];

        long teamId = task.AssigneeTeamId!.Value;
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IReadOnlyList<SearchTerm> terms = SearchFolding.SearchTerms(query.Text);
        IQueryable<TaskItem> others = db.Tasks.AsNoTracking().Where(scope.Tasks).Where(other => other.Id != task.Id);
        IQueryable<TaskItem> found = terms.Count > 0
            ? others.Where(other => other.Status != WorkStatus.Rejected).MatchingAll(other => other.NameSearchText, terms)
            : others.Where(other => other.ClosedAt == null && (other.ProjectId == task.ProjectId || other.Project.TeamId == teamId || other.AssigneeTeamId == teamId));
        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return await found.OrderBy(other => other.ClosedAt != null).ThenByDescending(other => EF.Functions.TrigramsSimilarity(other.Name, task.Name))
            .ThenByDescending(other => other.CreatedAt).ThenByDescending(other => other.Id)
            .Take(LinkableQuery.MAX_COUNT)
            .Select(SearchSuggestion.FromTaskIn(readableProjects))
            .ToListAsync(cancellationToken);
    }

    public async Task<StatusChangeResult> MergeAsync(MergeDuplicateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long originalId = form.OriginalId!.Value;
        StatusChangeResult result = StatusChangeResult.NONE;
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
            MergeChange merge = new() { TaskId = task.Id, OriginalId = original.Id };
            await relatedTasks.MergeAsync(merge, cancellationToken);
            await likes.MergeAsync(merge, cancellationToken);
            result = await RejectMovingDependenciesAsync(new DuplicateMerge(task, original, merge, form.IsNoticeHeld), cancellationToken);
            await KeepForUndoAsync(merge, result, cancellationToken);
        }, cancellationToken);
        return result;
    }

    public Task<AssignmentChangeResult> ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken) => hands.ForwardAsync(form, cancellationToken);

    public Task ClaimAsync(long taskId, CancellationToken cancellationToken) =>
        hands.ChangeAsync(new TaskHandIntentionBase.Claim(taskId), cancellationToken);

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

    /// <summary>
    ///     Rejects a duplicate and gives its dependencies to the original: tasks it blocked are released by the rejection when the original
    ///     is closed, and wait on the original when it is open.
    /// </summary>
    private async Task<StatusChangeResult> RejectMovingDependenciesAsync(DuplicateMerge merge, CancellationToken cancellationToken)
    {
        if (!merge.Original.IsClosed)
        {
            await dependencies.MoveAsync(merge.Change, cancellationToken);
            return await RejectAsync(merge, cancellationToken);
        }

        StatusChangeResult result = await RejectAsync(merge, cancellationToken);
        await dependencies.MoveAsync(merge.Change, cancellationToken);
        return result;
    }

    /// <summary>Makes the duplicate Rejected, ending the round of a review of it and withdrawing its open Decision requests.</summary>
    private async Task<StatusChangeResult> RejectAsync(DuplicateMerge merge, CancellationToken cancellationToken)
    {
        TaskReviewState state = await reviews.FindStateAsync(merge.Duplicate, cancellationToken);
        return await statuses.SetByHandAsync(new StatusByHand(merge.Duplicate, state, WorkStatus.Rejected) { IsMerge = true, IsNoticeHeld = merge.IsNoticeHeld }, cancellationToken);
    }

    /// <summary>Keeps what <paramref name="merge" /> moved under the token <paramref name="rejection" /> answers, when it can be undone.</summary>
    private async Task KeepForUndoAsync(MergeChange merge, StatusChangeResult rejection, CancellationToken cancellationToken)
    {
        if (rejection is not { UndoToken: { } token, UndoExpiresAt: { } expiresAt })
            return;

        await changes.SaveSoFarAsync(cancellationToken);
        (merge.Token, merge.ExpiresAt, merge.ActorId) = (token, expiresAt, actor.RequirePersonId());
        merge.ActivityIds = db.TaskActivities.Local.Where(entry => entry.TaskId != merge.TaskId).Select(entry => entry.Id).ToArray();
        db.MergeChanges.Add(merge);
    }

    /// <summary>How many tasks wait in the Intake of each of the teams that <paramref name="scope" /> does not let the caller read; none for a team without any.</summary>
    private Task<Dictionary<long, int>> CountHiddenAsync(long[] teamIds, ReadScope scope, CancellationToken cancellationToken)
    {
        IQueryable<TaskItem> readable = db.Tasks.Where(scope.Tasks);
        return db.Tasks.Where(TaskItem.IS_IN_INTAKE)
            .Where(task => teamIds.Contains(task.AssigneeTeamId!.Value) && !readable.Any(item => item.Id == task.Id))
            .GroupBy(task => task.AssigneeTeamId!.Value)
            .Select(team => new { TeamId = team.Key, Count = team.Count() })
            .ToDictionaryAsync(team => team.TeamId, team => team.Count, cancellationToken);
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

        int memberCapacity = await memberLoads.ReadMemberCapacityAsync(cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking()
            .Include(membership => membership.Person)
            .Where(membership => triagedTeams.Contains(membership.TeamId) && membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        long[] memberIds = memberships.Select(membership => membership.PersonId).Distinct().ToArray();
        Dictionary<long, TaskLoadCounts> taskCounts = memberIds.Length == 0 ? [] : await memberLoads.ReadTaskCountsAsync(memberIds, calendar.LastWorkingDayOfWeek(), cancellationToken);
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

    private async Task<Dictionary<long, int>> ReadWaitingReviewsAsync(long[] memberIds, CancellationToken cancellationToken)
    {
        Dictionary<long, int> waiting = [];
        List<Deliverable> deliverables = await db.Deliverables.AsNoTracking()
            .Include(deliverable => deliverable.Reviewers).ThenInclude(reviewer => reviewer.Person)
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

    /// <summary>A duplicate being merged into the original, with what that moves.</summary>
    private readonly record struct DuplicateMerge(TaskItem Duplicate, TaskItem Original, MergeChange Change, bool IsNoticeHeld);

    private sealed record TeamLoads(Dictionary<long, IReadOnlyList<MemberLoad>> ByTeam, int MemberCapacity);
}
