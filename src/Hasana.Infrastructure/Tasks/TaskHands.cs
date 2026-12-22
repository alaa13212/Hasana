using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Shifting;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskHands(
    HasanaDbContext db,
    IWorkChanges changes,
    ITeamRights rights,
    ITriageGate triage,
    IActivityLog activity,
    IProjectActivityLog projectActivity,
    INoticeProducer notices,
    IReviewFollowUp followUp,
    IDateShifts shifts,
    ITaskAccess tasks,
    ICurrentSession session,
    TimeProvider clock) : ITaskHands
{
    private const int MAX_RECENT_ASSIGNEES = 5;

    public async Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
        return AssignmentRule.MayAssign(attempt.Assigner, attempt.IsLeadOnly);
    }

    public async Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Person)
            .Where(membership => membership.TeamId == teamId && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return memberships
            .Where(membership => AssignmentRule.Check(attempt with { AssigneeRole = membership.Role }) is null)
            .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(membership => membership.PersonId)
            .Select(membership => PersonSummary.From(membership.Person))
            .ToList();
    }

    public async Task<IReadOnlyList<TeamChoice>> ListDestinationsAsync(CancellationToken cancellationToken)
    {
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Person)
            .Where(membership => membership.Role != TeamRole.Guest && membership.Person.DeactivatedAt == null)
            .OrderBy(membership => membership.Person.Name).ThenBy(membership => membership.PersonId)
            .ToListAsync(cancellationToken);
        ILookup<long, PersonSummary> people = memberships.ToLookup(membership => membership.TeamId, membership => PersonSummary.From(membership.Person));
        return teams.Select(team => new TeamChoice(team.Id, team.Name, people[team.Id].ToList())).ToList();
    }

    public async Task<IReadOnlyList<RecentAssignee>> ListRecentAssigneesAsync(long teamId, bool isTeamOnly, CancellationToken cancellationToken)
    {
        if (!await MayAssignAsync(teamId, cancellationToken))
            return [];

        long callerId = session.RequirePersonId();
        long[] teamIds = isTeamOnly ? [teamId] : await ReadAssigningTeamsAsync(callerId, cancellationToken);
        IQueryable<TeamMembership> seats = db.TeamMemberships.AsNoTracking()
            .Where(seat => teamIds.Contains(seat.TeamId) && seat.Role != TeamRole.Guest && seat.PersonId != callerId && seat.Person.DeactivatedAt == null);
        List<long> recent = await db.TaskActivities
            .Where(entry => entry.ActorId == callerId && entry.Kind == ActivityKind.Assigned && seats.Any(seat => seat.PersonId == entry.TargetId))
            .GroupBy(entry => entry.TargetId!.Value)
            .OrderByDescending(entries => entries.Max(entry => entry.At)).ThenByDescending(entries => entries.Max(entry => entry.Id))
            .Select(entries => entries.Key)
            .Take(MAX_RECENT_ASSIGNEES)
            .ToListAsync(cancellationToken);
        List<TeamMembership> theirs = await InPlacingOrder(seats.Where(seat => recent.Contains(seat.PersonId)), teamId).ToListAsync(cancellationToken);
        return recent
            .Select(personId => theirs.FirstOrDefault(seat => seat.PersonId == personId))
            .OfType<TeamMembership>()
            .Select(seat => new RecentAssignee(seat.PersonId, seat.TeamId))
            .ToList();
    }

    public async Task<AssignmentPlacement> PlaceAsync(TaskItem task, AssignTaskForm form, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = await KeepWaitingUnlessTriagedAsync(task, await PlaceInTeamAsync(task.AssigningTeamId, form, cancellationToken), cancellationToken);
        if (task.IsClosed && (placement.AssigneeId is null || placement.TeamId != task.AssigningTeamId))
            throw new RefusedException(Refusal.ClosedTaskNotSentToTeam);

        return placement;
    }

    public Task ChangeAsync(TaskHandIntentionBase intention, CancellationToken cancellationToken) =>
        intention switch
        {
            TaskHandIntentionBase.Assign assign => AssignAsync(assign.Form, cancellationToken),
            TaskHandIntentionBase.HandOff handOff => HandOffAsync(handOff.Form, cancellationToken),
            TaskHandIntentionBase.Return returned => ReturnAsync(returned.Form, cancellationToken),
            TaskHandIntentionBase.Forward forward => ForwardAsync(forward.Form, cancellationToken),
            TaskHandIntentionBase.Claim claim => ClaimAsync(claim.TaskId, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(intention)),
        };

    /// <summary>Memberships in the order a person's teams are tried for a task of <paramref name="taskTeamId" />: that team, then the others by name.</summary>
    private static IQueryable<TeamMembership> InPlacingOrder(IQueryable<TeamMembership> memberships, long taskTeamId) =>
        memberships.OrderByDescending(membership => membership.TeamId == taskTeamId).ThenBy(membership => membership.Team.Name).ThenBy(membership => membership.TeamId);

    /// <summary>The ids of the teams the person assigns in.</summary>
    private async Task<long[]> ReadAssigningTeamsAsync(long personId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(personId, cancellationToken);
        List<long> leadOnly = await db.Teams.Where(team => team.IsLeadOnly).Select(team => team.Id).ToListAsync(cancellationToken);
        return tree.TeamIds.Where(id => AssignmentRule.MayAssign(tree.RightsIn(id, standing), leadOnly.Contains(id))).ToArray();
    }

    private async Task AssignAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await shifts.ChangeWithDependentsAsync(new ShiftRoots([form.TaskId], () => MayPushDueLaterAsync(form, cancellationToken)), downstream => changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            bool isInIntake = task.IsInIntake;
            AssignmentPlacement placement = await PlaceAsync(task, form, cancellationToken);

            if (placement.AssigneeId is not null)
                await ApplyDirectAssignmentAsync(task, new DirectAssignment(placement, form.DueDate, isInIntake) { Downstream = downstream }, cancellationToken);
            else
                await ApplyIntakeArrivalAsync(task, placement, cancellationToken);
        }, cancellationToken), cancellationToken);
    }

    /// <summary>Whether <paramref name="form" /> names a Due date later than the task's, or one for a task without, as only such a move shifts dependents.</summary>
    private async Task<bool> MayPushDueLaterAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        if (form.DueDate is not { } due)
            return false;

        DateOnly? current = (await tasks.RequireReadAsync(form.TaskId, cancellationToken)).DueDate;
        return current is null || due > current;
    }

    private async Task HandOffAsync(SendToTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (!AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()))
                throw new RefusedException(Refusal.NotTheAssignee);

            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotHandedOff);

            if (teamId == task.AssigneeTeamId)
                throw new RefusedException(Refusal.AlreadyInThatTeam);

            await RequireTeamExistsAsync(teamId, cancellationToken);
            await ApplyIntakeArrivalAsync(task, new AssignmentPlacement(teamId), cancellationToken);
        }, cancellationToken);
    }

    private async Task ReturnAsync(ReturnTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (!AssignmentRule.MayPassOn(task.AssigneeId, session.RequirePersonId()))
                throw new RefusedException(Refusal.NotTheAssignee);

            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReturned);

            long teamId = task.AssigningTeamId;
            activity.Record(task, new ActivityChange(ActivityKind.ReturnedToIntake, To: form.Note.Trim(), TargetId: teamId));
            if (task.IsMilestone)
            {
                task.Place(new AssignmentPlacement(teamId), clock.GetUtcNow());
                return;
            }

            await notices.ProduceLandedAsync(task, teamId, cancellationToken);
            activity.RecordStartMoved(task, task.SendToIntake(teamId, clock.GetUtcNow()));
        }, cancellationToken);
    }

    private async Task ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (!task.IsInIntake)
                throw new RefusedException(Refusal.NotInIntake);

            if (!await triage.MayTriageAsync(task, cancellationToken))
                throw new RefusedException(Refusal.TriageNotAllowed);

            if (teamId == task.AssigneeTeamId)
                throw new RefusedException(Refusal.AlreadyInThatIntake);

            await RequireTeamExistsAsync(teamId, cancellationToken);
            await ApplyIntakeArrivalAsync(task, new AssignmentPlacement(teamId), cancellationToken);
        }, cancellationToken);
    }

    private async Task ClaimAsync(long taskId, CancellationToken cancellationToken)
    {
        await changes.ChangeTaskAsReaderAsync(taskId, async task =>
        {
            long claimerId = session.RequirePersonId();
            await db.HoldPersonSharedAsync(claimerId, cancellationToken);
            if (!task.IsInIntake)
                throw new RefusedException(Refusal.NotInIntake);

            if (!await triage.MayClaimAsync(task, cancellationToken))
                throw new RefusedException(Refusal.ClaimNotAllowed);

            await ApplyDirectAssignmentAsync(task, new DirectAssignment(new AssignmentPlacement(task.AssigneeTeamId!.Value, claimerId), null, true), cancellationToken);
        }, cancellationToken);
    }

    private async Task ApplyDirectAssignmentAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = assignment.Placement;
        long assigneeId = placement.AssigneeId!.Value;
        long actorId = session.RequirePersonId();
        bool isHandOff = await RecordHandOffAsync(task, placement, cancellationToken);
        if (assigneeId != task.AssigneeId)
        {
            activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId));
            await FollowAsync(task, assigneeId, cancellationToken);
            await notices.ProduceAssignedAsync(task, assigneeId, cancellationToken);
        }
        else if (!isHandOff && task.AssigneeTeamId is { } fromTeamId && fromTeamId != placement.TeamId)
        {
            if (actorId == assigneeId)
                await RecordHandedOffActivityAsync(task, placement.TeamId, cancellationToken);
            else
                activity.Record(task, new ActivityChange(ActivityKind.AssignedToTeam, null, await TeamNameAsync(placement.TeamId, cancellationToken), placement.TeamId));
        }

        await RequireDueDateChangeAllowedAsync(task, assignment, cancellationToken);
        task.Place(placement, clock.GetUtcNow());
        task.LeaveIntake();
        await ApplyDueDateOnAssignAsync(task, assignment, cancellationToken);
    }

    private async Task RequireDueDateChangeAllowedAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        if (assignment.IsInIntake || assignment.DueDate is not { } explicitDue || explicitDue == task.DueDate)
            return;

        await tasks.RequireMayChangeDatesAsync(task, cancellationToken);
    }

    private async Task ApplyDueDateOnAssignAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        TaskSpan? spanBefore = TaskSpan.Of(task);
        DueDateChange? change = null;
        if (assignment.IsInIntake)
        {
            bool isRepeatCopy = await db.IsRepeatCopyAsync(task.Id, cancellationToken);
            DateOnly? nextDue = assignment.DueDate ?? new AcceptDates(task.RequestedDate, task.DueDate, isRepeatCopy).DueDateWhenNoneNamed;
            if (nextDue is not null || task.DueDate is not null)
                change = task.AcceptDueDate(nextDue);
        }
        else if (assignment.DueDate is { } explicitDue && explicitDue != task.DueDate)
            change = task.ChangeDueDate(explicitDue);

        if (change is not { } applied)
            return;

        if (applied.From != applied.To)
        {
            activity.Record(task, ActivityChange.DueDateMoved(task, new DateMove(applied.From, applied.To)));
            if (task.IsMilestone)
                projectActivity.Record(task.ProjectId, ProjectActivityChange.OfMilestoneMoved(task, new DateMove(applied.From, applied.To)));

            activity.RecordStartMoved(task, applied.Start);
            activity.RecordRepeatStopped(task, applied);
            await followUp.NoteDueDateChangedAsync(task, cancellationToken);
        }

        if (applied.ShouldTellRequester || applied.DidPassRequested)
            await notices.ProduceDueDateChangeAsync(task, DueDateNotice.From(applied), cancellationToken);

        if (new SpanMove(spanBefore, TaskSpan.Of(task)) is { IsLater: true } moved)
            await shifts.ShiftAsync(new ShiftCause(shifts.IssueTicket(isNoticeHeld: false), assignment.Downstream) { Moved = new Dictionary<long, SpanMove> { [task.Id] = moved } }, cancellationToken);
    }

    private async Task ApplyIntakeArrivalAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        bool isLanding = task.AssigneeTeamId != placement.TeamId || task.AssigneeId is not null;
        bool isForward = task.IsInIntake && task.AssigneeTeamId != placement.TeamId;
        if (isForward)
            placement = placement with { SuggestedAssigneeId = placement.SuggestedAssigneeId ?? task.SuggestedAssigneeId };

        if (!isLanding)
        {
            if (task.SuggestedAssigneeId != placement.SuggestedAssigneeId)
                task.Place(placement, clock.GetUtcNow());

            return;
        }

        if (task.IsMilestone)
        {
            await PlaceMilestoneInTeamAsync(task, placement, cancellationToken);
            return;
        }

        long actorId = session.RequirePersonId();
        if (task.RequesterId is null)
        {
            task.RequesterId = actorId;
            await FollowAsync(task, actorId, cancellationToken);
        }

        if (!await RecordHandOffAsync(task, placement, cancellationToken))
        {
            string? from = isForward ? await TeamNameAsync(task.AssigneeTeamId!.Value, cancellationToken) : null;
            ActivityKind kind = isForward ? ActivityKind.Forwarded : ActivityKind.AssignedToTeam;
            activity.Record(task, new ActivityChange(kind, from, await TeamNameAsync(placement.TeamId, cancellationToken), placement.TeamId));
        }

        await notices.ProduceLandedAsync(task, placement.TeamId, cancellationToken);
        task.Place(placement, clock.GetUtcNow());
        activity.RecordStartMoved(task, task.EnterIntake(clock.GetUtcNow(), shouldKeepAge: isForward));
    }

    /// <summary>Gives the Milestone to the team <paramref name="placement" /> names with no person, belonging to that team without landing in its Intake.</summary>
    private async Task PlaceMilestoneInTeamAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        if (!await RecordHandOffAsync(task, placement, cancellationToken))
            activity.Record(task, new ActivityChange(ActivityKind.AssignedToTeam, null, await TeamNameAsync(placement.TeamId, cancellationToken), placement.TeamId));

        task.Place(placement with { SuggestedAssigneeId = null }, clock.GetUtcNow());
    }

    private async Task<AssignmentPlacement> PlaceInTeamAsync(long teamId, AssignTaskForm form, CancellationToken cancellationToken)
    {
        if (!await MayAssignAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.AssignmentNotAllowed);

        if (form.PersonId is { } personId)
            return await PlacePersonAsync(new Wanted(teamId, personId, form.TeamId), cancellationToken);

        if (form.TeamId is not { } destination)
            throw new RefusedException(Refusal.UnknownPerson);

        await RequireTeamExistsAsync(destination, cancellationToken);
        return new AssignmentPlacement(destination);
    }

    private async Task<AssignmentPlacement> PlacePersonAsync(Wanted wanted, CancellationToken cancellationToken)
    {
        await db.HoldPersonSharedAsync(wanted.PersonId, cancellationToken);
        if (!await db.People.AnyAsync(person => person.Id == wanted.PersonId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        IQueryable<TeamMembership> theirs = db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.PersonId == wanted.PersonId && (wanted.NamedTeamId == null || membership.TeamId == wanted.NamedTeamId));
        List<TeamMembership> seats = await InPlacingOrder(theirs, wanted.TaskTeamId).ToListAsync(cancellationToken);
        foreach (TeamMembership seat in seats)
        {
            AssignmentAttempt attempt = await AttemptAsync(seat.TeamId, seat.Role, cancellationToken);
            if (AssignmentRule.Check(attempt) is null)
                return new AssignmentPlacement(seat.TeamId, wanted.PersonId);
        }

        TeamMembership? receiving = seats.FirstOrDefault(seat => seat.Role != TeamRole.Guest);
        if (receiving is not null)
            return new AssignmentPlacement(receiving.TeamId, SuggestedAssigneeId: wanted.PersonId);

        throw new RefusedException(seats.Count > 0 ? Refusal.GuestCannotBeAssigned : Refusal.AssigneeNotInTeam);
    }

    private async Task<AssignmentPlacement> KeepWaitingUnlessTriagedAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        if (placement.AssigneeId is null || !task.IsInIntake || await triage.MayTriageAsync(task, cancellationToken))
            return placement;

        if (placement.TeamId == task.AssigneeTeamId)
            throw new RefusedException(Refusal.TriageNotAllowed);

        return new AssignmentPlacement(placement.TeamId, SuggestedAssigneeId: placement.AssigneeId);
    }

    private async Task<bool> RecordHandOffAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        if (!task.IsHandOff(personId, placement))
            return false;

        long fromId = task.AssigneeTeamId!.Value;
        await FollowAsync(task, personId, cancellationToken);
        task.HandOffs.Add(new HandOff { PersonId = personId, TeamId = fromId });
        await RecordHandedOffActivityAsync(task, placement.TeamId, cancellationToken);
        return true;
    }

    private async Task RecordHandedOffActivityAsync(TaskItem task, long toTeamId, CancellationToken cancellationToken)
    {
        long fromId = task.AssigneeTeamId!.Value;
        Dictionary<long, string> names = await db.Teams.Where(team => team.Id == fromId || team.Id == toTeamId)
            .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);
        activity.Record(task, new ActivityChange(ActivityKind.HandedOff, names[fromId], names[toTeamId], toTeamId));
    }

    private async Task FollowAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (await db.TaskFollowers.FindAsync([task.Id, personId], cancellationToken) is null)
            db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });
    }

    private async Task RequireTeamExistsAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);
    }

    private async Task<AssignmentAttempt> AttemptAsync(long teamId, TeamRole? assigneeRole, CancellationToken cancellationToken)
    {
        TeamRights assigner = await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken);
        bool isLeadOnly = await db.Teams.Where(team => team.Id == teamId).Select(team => team.IsLeadOnly).SingleAsync(cancellationToken);
        return new AssignmentAttempt(assigner, isLeadOnly, assigneeRole);
    }

    private Task<string> TeamNameAsync(long teamId, CancellationToken cancellationToken) =>
        db.Teams.Where(team => team.Id == teamId).Select(team => team.Name).SingleAsync(cancellationToken);

    /// <summary>A direct assignment with the optional Due date set when accepting from Intake.</summary>
    private readonly record struct DirectAssignment(AssignmentPlacement Placement, DateOnly? DueDate, bool IsInIntake)
    {
        /// <summary>The tasks downstream of the task that the change already holds; null when it holds only the task.</summary>
        public HeldDownstream? Downstream { get; init; }
    }

    /// <summary>The person asked for on a task of a team, and the team of theirs named with them, if any.</summary>
    private readonly record struct Wanted(long TaskTeamId, long PersonId, long? NamedTeamId);
}
