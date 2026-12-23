using Hasana.Application.Jobs;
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
using Hasana.Infrastructure.People;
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
    IDateChangeRecorder recorder,
    IJobQueue jobs,
    ITaskAccess tasks,
    ICurrentSession session,
    IChangeActor actor,
    TimeProvider clock) : ITaskHands
{
    private const int MAX_RECENT_ASSIGNEES = 5;

    public async Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
        return AssignmentRule.MayAssign(attempt.Assigner, attempt.IsLeadOnly);
    }

    public async Task<IReadOnlySet<long>> ListAssigningTeamsAsync(CancellationToken cancellationToken) =>
        (await ReadAssigningTeamsAsync(session.RequirePersonId(), cancellationToken)).ToHashSet();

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

    public async Task<AssignmentChangeResult> AssignAsync(AssignTaskForm form, DateChangeTicket? sharedTicket, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        AssignmentChangeResult result = new();
        await shifts.ChangeWithDependentsAsync(new ShiftRoots([form.TaskId], () => MayPushDueLaterAsync(form, cancellationToken)), downstream => changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            bool isInIntake = task.IsInIntake;
            AssignmentPlacement placement = await PlaceAsync(task, form, cancellationToken);
            bool isTracked = !actor.IsAgent;
            DateChangeTicket ticket = sharedTicket ?? shifts.IssueTicket(isTracked && form.IsNoticeHeld);
            AssignmentTrace? trace = isTracked ? StartTrace(task, ticket) : null;

            DateChangeResult? dateResult = null;
            if (placement.AssigneeId is not null)
                dateResult = await ApplyDirectAssignmentAsync(task, new DirectAssignment(placement, form.DueDate, isInIntake) { Downstream = downstream, Trace = trace }, cancellationToken);
            else
                await ApplyIntakeArrivalAsync(task, new IntakeArrival(placement, trace), cancellationToken);

            result = await FinishAssignmentAsync(new AssignmentOutcome(task, trace, dateResult, sharedTicket is not null), cancellationToken);
        }, cancellationToken), cancellationToken);
        return result;
    }

    public Task ChangeAsync(TaskHandIntentionBase intention, CancellationToken cancellationToken) =>
        intention switch
        {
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

    private static AssignmentTrace StartTrace(TaskItem task, DateChangeTicket ticket) => new(
        new AssignmentChange
        {
            Token = ticket.Token,
            TaskId = task.Id,
            ActorId = ticket.ActorId,
            ExpiresAt = ticket.ExpiresAt,
            AssigneeIdBefore = task.AssigneeId,
            AssigneeTeamIdBefore = task.AssigneeTeamId,
            SuggestedAssigneeIdBefore = task.SuggestedAssigneeId,
            AssignedAtBefore = task.AssignedAt,
            IntakeEnteredAtBefore = task.IntakeEnteredAt,
            TriageTargetRemindedAtBefore = task.TriageTargetRemindedAt,
            RequesterIdBefore = task.RequesterId,
            QuestionAskedByIdBefore = task.QuestionAskedById,
            StartDateBefore = task.StartDate,
            IsClosed = task.IsClosed,
            IsMilestone = task.IsMilestone,
            IsNoticeHeld = ticket.IsNoticeHeld,
        },
        ticket);

    private async Task<AssignmentChangeResult> FinishAssignmentAsync(AssignmentOutcome outcome, CancellationToken cancellationToken)
    {
        if (outcome.Trace is not { } trace)
            return new AssignmentChangeResult { Dates = outcome.Dates };

        TaskItem task = outcome.Task;
        AssignmentChange record = trace.Record;
        bool hasAssignmentChanged = task.AssigneeId != record.AssigneeIdBefore
                                    || task.AssigneeTeamId != record.AssigneeTeamIdBefore
                                    || task.SuggestedAssigneeId != record.SuggestedAssigneeIdBefore
                                    || task.IntakeEnteredAt != record.IntakeEnteredAtBefore
                                    || task.RequesterId != record.RequesterIdBefore;
        if (!hasAssignmentChanged && outcome.Dates is null)
            return new AssignmentChangeResult();

        if (hasAssignmentChanged)
        {
            record.AssigneeIdAfter = task.AssigneeId;
            record.AssigneeTeamIdAfter = task.AssigneeTeamId;
            record.SuggestedAssigneeIdAfter = task.SuggestedAssigneeId;
            record.RequesterIdAfter = task.RequesterId;
            record.QuestionAskedByIdAfter = task.QuestionAskedById;
            record.AddedFollowerIds = trace.AddedFollowerIds.Distinct().ToArray();
            await changes.SaveSoFarAsync(cancellationToken);
            record.ActivityIds = trace.Entries.Select(entry => entry.Id).ToArray();
            record.AddedHandOffId = trace.AddedHandOff?.Id;
            db.AssignmentChanges.Add(record);
            if (!outcome.HasSharedTicket && outcome.Dates is null)
                await jobs.EnqueueAtAsync(new TaskUndoExpiry(trace.Ticket.Token), trace.Ticket.ExpiresAt, cancellationToken);
        }

        string? assigneeName = task.AssigneeId is { } assigneeId ? await PersonNameAsync(assigneeId, cancellationToken) : null;
        string? teamName = task.AssigneeTeamId is { } teamId ? await TeamNameAsync(teamId, cancellationToken) : null;
        string? suggestedName = task.SuggestedAssigneeId is { } suggestedId ? await PersonNameAsync(suggestedId, cancellationToken) : null;
        return new AssignmentChangeResult
        {
            UndoToken = trace.Ticket.Token,
            UndoExpiresAt = trace.Ticket.ExpiresAt,
            AssigneeName = assigneeName,
            TeamName = teamName,
            SuggestedAssigneeName = suggestedName,
            IsInIntake = task.IsInIntake,
            Dates = outcome.Dates,
        };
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
            await ApplyIntakeArrivalAsync(task, new IntakeArrival(new AssignmentPlacement(teamId)), cancellationToken);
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
            await ApplyIntakeArrivalAsync(task, new IntakeArrival(new AssignmentPlacement(teamId)), cancellationToken);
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

    private async Task<DateChangeResult?> ApplyDirectAssignmentAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = assignment.Placement;
        AssignmentTrace? trace = assignment.Trace;
        long assigneeId = placement.AssigneeId!.Value;
        long actorId = session.RequirePersonId();
        bool isHandOff = await RecordHandOffAsync(task, new IntakeArrival(placement, trace), cancellationToken);
        if (assigneeId != task.AssigneeId)
        {
            TaskActivity entry = activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId));
            trace?.Entries.Add(entry);
            if (await FollowAsync(task, assigneeId, cancellationToken))
                trace?.AddedFollowerIds.Add(assigneeId);

            if (trace is { Ticket.IsNoticeHeld: true })
                trace.Record.HeldAssignedToPersonId = assigneeId;
            else
                await notices.ProduceAssignedAsync(task, assigneeId, cancellationToken);
        }
        else if (!isHandOff && task.AssigneeTeamId is { } fromTeamId && fromTeamId != placement.TeamId)
        {
            TaskActivity entry = actorId == assigneeId
                ? await RecordHandedOffActivityAsync(task, placement.TeamId, cancellationToken)
                : activity.Record(task, new ActivityChange(ActivityKind.AssignedToTeam, null, await TeamNameAsync(placement.TeamId, cancellationToken), placement.TeamId));
            trace?.Entries.Add(entry);
        }

        await RequireDueDateChangeAllowedAsync(task, assignment, cancellationToken);
        task.Place(placement, clock.GetUtcNow());
        task.LeaveIntake();
        return await ApplyDueDateOnAssignAsync(task, assignment, cancellationToken);
    }

    private async Task RequireDueDateChangeAllowedAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        if (assignment.IsInIntake || assignment.DueDate is not { } explicitDue || explicitDue == task.DueDate)
            return;

        await tasks.RequireMayChangeDatesAsync(task, cancellationToken);
    }

    private async Task<DateChangeResult?> ApplyDueDateOnAssignAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        TaskSpan? spanBefore = TaskSpan.Of(task);
        DateOnly? originalDueDateBefore = task.OriginalDueDate;
        Repeat? repeatBefore = task.Repeat;
        int pushesBefore = task.PushCount;
        DueDatePause? pause = assignment.Trace is not null
            ? await db.OpenDueDatePauses.SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken)
            : null;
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
            return null;

        if (assignment.Trace is { } trace && applied.From != applied.To)
        {
            DateChange dateChange = trace.Ticket.ChangeOf(task.Id);
            dateChange.OriginalDueDateBefore = originalDueDateBefore;
            dateChange.PauseId = pause?.Id;
            dateChange.PauseDueDateChangedAtBefore = pause?.DueDateChangedAt;
            dateChange.Due = new DateMove(applied.From, applied.To);
            dateChange.Start = applied.Start;
            dateChange.DidCountPush = task.PushCount > pushesBefore;
            dateChange.StoppedRepeat = applied.DidStopRepeat ? repeatBefore : null;
            dateChange.ShouldTellRequester = applied.ShouldTellRequester;
            dateChange.DidPassRequested = applied.DidPassRequested;

            List<TaskActivity> dateEntries = [activity.Record(task, ActivityChange.DueDateMoved(task, dateChange.Due))];
            if (activity.RecordStartMoved(task, applied.Start) is { } started)
                dateEntries.Add(started);

            if (activity.RecordRepeatStopped(task, applied) is { } stopped)
                dateEntries.Add(stopped);

            await followUp.NoteDueDateChangedAsync(task, cancellationToken);
            await recorder.RecordAsync([new MadeDateChange(task, dateChange, dateEntries)], cancellationToken);
            ShiftList shifted = new SpanMove(spanBefore, TaskSpan.Of(task)) is { IsLater: true } movedSpan
                ? await shifts.ShiftAsync(new ShiftCause(trace.Ticket, assignment.Downstream) { Moved = new Dictionary<long, SpanMove> { [task.Id] = movedSpan } }, cancellationToken)
                : ShiftList.EMPTY;
            return new DateChangeResult
            {
                UndoToken = dateChange.Token,
                UndoExpiresAt = dateChange.ExpiresAt,
                Due = dateChange.Due,
                Start = dateChange.Start,
                IsMilestone = task.IsMilestone,
                DidStopRepeat = applied.DidStopRepeat,
                Shifted = shifted.Shifted,
                Kept = shifted.Kept,
            };
        }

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

        return null;
    }

    private async Task ApplyIntakeArrivalAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = arrival.Placement;
        AssignmentTrace? trace = arrival.Trace;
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
            await PlaceMilestoneInTeamAsync(task, new IntakeArrival(placement, trace), cancellationToken);
            return;
        }

        long actorId = session.RequirePersonId();
        if (task.RequesterId is null)
        {
            task.RequesterId = actorId;
            if (await FollowAsync(task, actorId, cancellationToken))
                trace?.AddedFollowerIds.Add(actorId);
        }

        if (!await RecordHandOffAsync(task, new IntakeArrival(placement, trace), cancellationToken))
        {
            string? from = isForward ? await TeamNameAsync(task.AssigneeTeamId!.Value, cancellationToken) : null;
            ActivityKind kind = isForward ? ActivityKind.Forwarded : ActivityKind.AssignedToTeam;
            TaskActivity entry = activity.Record(task, new ActivityChange(kind, from, await TeamNameAsync(placement.TeamId, cancellationToken), placement.TeamId));
            trace?.Entries.Add(entry);
        }

        if (trace is { Ticket.IsNoticeHeld: true })
            trace.Record.HeldLandedInTeamId = placement.TeamId;
        else
            await notices.ProduceLandedAsync(task, placement.TeamId, cancellationToken);

        task.Place(placement, clock.GetUtcNow());
        DateMove dropped = task.EnterIntake(clock.GetUtcNow(), shouldKeepAge: isForward);
        if (dropped.IsMoved && trace is not null)
            trace.Record.DidDropStartDate = true;

        if (activity.RecordStartMoved(task, dropped) is { } startEntry)
            trace?.Entries.Add(startEntry);
    }

    /// <summary>Gives the Milestone to the team <paramref name="arrival" /> names with no person, belonging to that team without landing in its Intake.</summary>
    private async Task PlaceMilestoneInTeamAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken)
    {
        if (!await RecordHandOffAsync(task, arrival, cancellationToken))
        {
            TaskActivity entry = activity.Record(task, new ActivityChange(ActivityKind.AssignedToTeam, null, await TeamNameAsync(arrival.Placement.TeamId, cancellationToken), arrival.Placement.TeamId));
            arrival.Trace?.Entries.Add(entry);
        }

        task.Place(arrival.Placement with { SuggestedAssigneeId = null }, clock.GetUtcNow());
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

    private async Task<bool> RecordHandOffAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        if (!task.IsHandOff(personId, arrival.Placement))
            return false;

        long fromId = task.AssigneeTeamId!.Value;
        if (await FollowAsync(task, personId, cancellationToken))
            arrival.Trace?.AddedFollowerIds.Add(personId);

        HandOff handOff = new() { PersonId = personId, TeamId = fromId };
        task.HandOffs.Add(handOff);
        if (arrival.Trace is not null)
            arrival.Trace.AddedHandOff = handOff;

        TaskActivity entry = await RecordHandedOffActivityAsync(task, arrival.Placement.TeamId, cancellationToken);
        arrival.Trace?.Entries.Add(entry);
        return true;
    }

    private async Task<TaskActivity> RecordHandedOffActivityAsync(TaskItem task, long toTeamId, CancellationToken cancellationToken)
    {
        long fromId = task.AssigneeTeamId!.Value;
        Dictionary<long, string> names = await db.Teams.Where(team => team.Id == fromId || team.Id == toTeamId)
            .ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);
        return activity.Record(task, new ActivityChange(ActivityKind.HandedOff, names[fromId], names[toTeamId], toTeamId));
    }

    /// <summary>Adds <paramref name="personId" /> as a follower of <paramref name="task" /> when not already following; answers whether they were added.</summary>
    private async Task<bool> FollowAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (await db.TaskFollowers.FindAsync([task.Id, personId], cancellationToken) is not null)
            return false;

        db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });
        return true;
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

    private Task<string> PersonNameAsync(long personId, CancellationToken cancellationToken) =>
        db.People.Where(person => person.Id == personId).Select(person => person.Name).SingleAsync(cancellationToken);

    /// <summary>What an assignment finished with, to persist its undo record and build its result.</summary>
    private readonly record struct AssignmentOutcome(TaskItem Task, AssignmentTrace? Trace, DateChangeResult? Dates, bool HasSharedTicket);

    /// <summary>The undo record, ticket and side effects captured during an in-flight assignment.</summary>
    private sealed class AssignmentTrace(AssignmentChange record, DateChangeTicket ticket)
    {
        public AssignmentChange Record { get; } = record;

        public DateChangeTicket Ticket { get; } = ticket;

        public List<TaskActivity> Entries { get; } = [];

        public List<long> AddedFollowerIds { get; } = [];

        public HandOff? AddedHandOff { get; set; }
    }

    /// <summary>A direct assignment with the optional Due date set when accepting from Intake.</summary>
    private readonly record struct DirectAssignment(AssignmentPlacement Placement, DateOnly? DueDate, bool IsInIntake)
    {
        /// <summary>The tasks downstream of the task that the change already holds; null when it holds only the task.</summary>
        public HeldDownstream? Downstream { get; init; }

        /// <summary>The trace recording what the assignment changed; null when the action offers no Undo.</summary>
        public AssignmentTrace? Trace { get; init; }
    }

    /// <summary>A team placement with the trace recording what an undoable assignment changes.</summary>
    private readonly record struct IntakeArrival(AssignmentPlacement Placement, AssignmentTrace? Trace = null);

    /// <summary>The person asked for on a task of a team, and the team of theirs named with them, if any.</summary>
    private readonly record struct Wanted(long TaskTeamId, long PersonId, long? NamedTeamId);
}
