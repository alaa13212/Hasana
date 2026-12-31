using Hasana.Application.Forms;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Forms;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Shifting;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskHands(
    HasanaDbContext db,
    IWorkChanges changes,
    ITriageGate triage,
    IActivityLog activity,
    INoticeProducer notices,
    IGatheredNotices gathered,
    IDateShifts shifts,
    IDueDateMoves moves,
    IJobQueue jobs,
    ITaskAccess tasks,
    IChangeActor actor,
    IFormRequirement requirement,
    ISharedReads reads,
    TimeProvider clock) : ITaskHands
{
    private const int MAX_RECENT_ASSIGNEES = 5;

    public async Task<bool> MayAssignAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
        return AssignmentRule.MayAssign(attempt.Assigner, attempt.IsLeadOnly);
    }

    public async Task<bool> MayAssignSelfAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
        return AssignmentRule.Check(attempt with { AssigneeRole = attempt.Assigner.Role }) is null && !await IsRetiredAsync(teamId, cancellationToken);
    }

    public async Task<IReadOnlySet<long>> ListAssigningTeamsAsync(CancellationToken cancellationToken) =>
        (await ReadAssigningTeamsAsync(cancellationToken)).ToHashSet();

    public Task<IReadOnlyList<long>> ListTeamsTakingCallerAsync(CancellationToken cancellationToken) =>
        ReadTeamsWhereAsync(attempt => AssignmentRule.Check(attempt with { AssigneeRole = attempt.Assigner.Role }) is null, cancellationToken);

    public async Task<IReadOnlyList<PersonSummary>> ListAssignableAsync(long teamId, CancellationToken cancellationToken)
    {
        AssignmentAttempt attempt = await AttemptAsync(teamId, null, cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().OfTeamsInUse().Include(membership => membership.Person)
            .Where(membership => membership.TeamId == teamId && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return memberships
            .Where(membership => AssignmentRule.Check(attempt with { AssigneeRole = membership.Role }) is null)
            .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(membership => membership.PersonId)
            .Select(membership => PersonSummary.From(membership.Person))
            .ToList();
    }

    public async Task<IReadOnlySet<long>> FindTeamsTakingAsync(long personId, IReadOnlyCollection<long> teamIds, CancellationToken cancellationToken) =>
        (await db.TeamMemberships.Assignable()
            .Where(membership => membership.PersonId == personId && teamIds.Contains(membership.TeamId))
            .Select(membership => membership.TeamId).ToListAsync(cancellationToken)).ToHashSet();

    public async Task<IReadOnlyList<TeamChoice>> ListDestinationsAsync(CancellationToken cancellationToken)
    {
        List<Team> teams = await db.Teams.AsNoTracking().InUse().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().Assignable().Include(membership => membership.Person)
            .OrderBy(membership => membership.Person.Name).ThenBy(membership => membership.PersonId)
            .ToListAsync(cancellationToken);
        ILookup<long, PersonSummary> people = memberships.ToLookup(membership => membership.TeamId, membership => PersonSummary.From(membership.Person));
        return teams.Select(team => TeamChoice.From(team, people[team.Id])).ToList();
    }

    public async Task<IReadOnlyList<TeamChoice>> ListChoicesForAllAsync(IReadOnlyCollection<TaskItem> given, CancellationToken cancellationToken)
    {
        HashSet<long> assigning = (await ReadAssigningTeamsAsync(cancellationToken)).ToHashSet();
        if (given.Any(task => !assigning.Contains(task.AssigningTeamId)))
            return [];

        IntakeRights intake = await triage.ReadRightsAsync(given, cancellationToken);
        bool canGiveAtOnce = given.All(task => !task.IsInIntake || intake.TriagedIds.Contains(task.Id));
        IReadOnlySet<long> requiring = await requirement.FindRequiringTeamsAsync(given, cancellationToken);
        long[] teamIds = given.Select(task => task.AssigningTeamId).Distinct().ToArray();
        HashSet<long> retired = await db.ReadRetiredTeamsAsync(teamIds, cancellationToken);
        return (await ListDestinationsAsync(cancellationToken))
            .Select(team => canGiveAtOnce && assigning.Contains(team.Id) && given.All(task => retired.Contains(task.AssigningTeamId) || MayMoveTo(task, team.Id)) ? team : team.WithNobody())
            .Select(team => team.RequiringFormIn(requiring))
            .ToList();
    }

    public async Task<long[]> FindPushedByAcceptingAsync(IReadOnlyCollection<TaskItem> given, DateOnly? due, CancellationToken cancellationToken)
    {
        List<TaskItem> waiting = given.Where(task => task.IsInIntake).ToList();
        if (waiting.Count == 0)
            return [];

        IReadOnlySet<long> copies = await db.FindRepeatCopiesAsync(waiting.Select(task => task.Id).ToList(), cancellationToken);
        return waiting.Where(task => SpanMove.Of(new DueDateMove(task, DueDateMoveKind.Accepting) { Due = new DateUpdate(due ?? DueWhenAccepted(task, copies.Contains(task.Id))) }).IsLater)
            .Select(task => task.Id)
            .ToArray();
    }

    public async Task<IReadOnlyList<RecentAssignee>> ListRecentAssigneesAsync(long teamId, bool isTeamOnly, CancellationToken cancellationToken)
    {
        if (!await MayAssignAsync(teamId, cancellationToken))
            return [];

        long callerId = actor.RequirePersonId();
        long[] teamIds = isTeamOnly ? [teamId] : await ReadAssigningTeamsAsync(cancellationToken);
        IQueryable<TeamMembership> seats = db.TeamMemberships.AsNoTracking().Assignable().Where(seat => teamIds.Contains(seat.TeamId) && seat.PersonId != callerId);
        List<long> recent = await db.TaskActivities
            .Where(entry => entry.ActorId == callerId && entry.Kind == ActivityKind.Assigned && seats.Any(seat => seat.PersonId == entry.TargetId))
            .GroupBy(entry => entry.TargetId!.Value)
            .OrderByDescending(entries => entries.Max(entry => entry.At)).ThenByDescending(entries => entries.Max(entry => entry.Id))
            .Select(entries => entries.Key)
            .Take(MAX_RECENT_ASSIGNEES)
            .ToListAsync(cancellationToken);
        List<TeamMembership> theirs = await seats.Where(seat => recent.Contains(seat.PersonId)).InPlacingOrder(teamId).ToListAsync(cancellationToken);
        return recent
            .Select(personId => theirs.FirstOrDefault(seat => seat.PersonId == personId))
            .OfType<TeamMembership>()
            .Select(seat => new RecentAssignee(seat.PersonId, seat.TeamId))
            .ToList();
    }

    public async Task<AssignmentPlacement> PlaceAsync(TaskItem task, AssignTaskForm form, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = await KeepWaitingUnlessTriagedAsync(task, await PlaceInTeamAsync(task.AssigningTeamId, form, cancellationToken), cancellationToken);
        bool isRefused = (task.IsClosed && placement.AssigneeId is null) || !MayMoveTo(task, placement.TeamId);
        if (isRefused && !await IsRetiredAsync(task.AssigningTeamId, cancellationToken))
            throw new RefusedException(Refusal.ClosedTaskNotSentToTeam);

        return placement;
    }

    public Task<AssignmentChangeResult> AssignAsync(AssignTaskForm form, DateChangeTicket? sharedTicket, CancellationToken cancellationToken) =>
        AssignAsync(new AssignmentRequest(form, sharedTicket), cancellationToken);

    public Task AssignInSelectionAsync(AssignTaskForm form, CancellationToken cancellationToken) =>
        AssignAsync(new AssignmentRequest(form, null) { IsInSelection = true }, cancellationToken);

    public async Task SendToIntakeAsync(TaskItem task, AssignTaskForm form, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = await PlaceAsync(task, form, cancellationToken);
        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskNotSentToTeam);

        await ApplyIntakeArrivalAsync(task, new IntakeArrival(new AssignmentPlacement(placement.TeamId, SuggestedAssigneeId: form.PersonId)), cancellationToken);
    }

    public async Task<AssignmentPlacement> PlaceNewAsync(AssigneeWish wish, CancellationToken cancellationToken) =>
        (await FindPlaceAsync(wish, cancellationToken)).Placement ?? new AssignmentPlacement(wish.NamedTeamId ?? wish.TaskTeamId);

    public Task<AssignmentPlacement> PlaceNewOnCallerAsync(long teamId, CancellationToken cancellationToken) =>
        PlaceNewAsAskedAsync(teamId, new AssignTaskForm { PersonId = actor.RequirePersonId(), TeamId = teamId }, cancellationToken);

    public Task<AssignmentPlacement> PlaceNewAsAskedAsync(long teamId, AssignTaskForm form, CancellationToken cancellationToken) => PlaceInTeamAsync(teamId, form, cancellationToken);

    public async Task<IReadOnlyList<PlacedTask>> PlaceDatedAsync<TAssignee>(IEnumerable<DatedTask<TAssignee>> made, AssigneePlaces<TAssignee> places) where TAssignee : notnull
    {
        Dictionary<TAssignee, AssignmentPlacement?> placements = new();
        List<PlacedTask> placed = new();
        foreach ((TaskItem task, TAssignee assignee, DateOnly? start, DateOnly? due) in made)
        {
            if (!placements.TryGetValue(assignee, out AssignmentPlacement? placement))
                placements[assignee] = placement = await places.FindAsync(assignee);

            if (placement is { } place)
                placed.Add(new PlacedTask(task, place));

            if (placement is { } asked && asked.TeamId != places.TeamId && !task.IsMilestone)
            {
                task.RequestedDate = due;
                continue;
            }

            task.AcceptDueDate(due);
            if (placement is not { AssigneeId: null })
                task.SetStartDate(start);
        }

        return placed;
    }

    public async Task GiveNewAsync(IReadOnlyCollection<PlacedTask> given, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        long[] receivingIds = given.Where(task => task.Placement.AssigneeId is null).Select(task => task.Placement.TeamId).Distinct().ToArray();
        Dictionary<long, string> names = await db.Teams.Where(team => receivingIds.Contains(team.Id)).ToDictionaryAsync(team => team.Id, team => team.Name, cancellationToken);
        Dictionary<TaskItem, long?> assigneeIds = given.ToDictionary(task => task.Task, task => task.Placement.AssigneeId);
        await notices.ProducePlacedAsync(given.Where(IsTold).ToList(), cancellationToken);
        foreach ((TaskItem task, AssignmentPlacement placement) in given)
        {
            if ((placement.AssigneeId ?? actor.PersonId) is { } followerId)
                db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = followerId });

            activity.Record(task, placement.AssigneeId is { } assigneeId
                ? new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId) { AssigneeTeamId = placement.TeamId }
                : new ActivityChange(ActivityKind.AssignedToTeam, To: names[placement.TeamId], TargetId: placement.TeamId) { AssigneeTeamId = placement.TeamId });
            if (placement.AssigneeId is { } givenToId)
                task.NoteAssigner(actor.PersonId, givenToId);

            task.Place(placement, now);
            if (!task.IsInIntake)
                continue;

            task.RequesterId ??= actor.PersonId;
            activity.RecordStartMoved(task, task.EnterIntake(now));
        }

        bool IsTold(PlacedTask placed) => placed.Placement.AssigneeId is { } assigneeId
            ? placed.Task.Parent is not { } parent || assigneeIds.GetValueOrDefault(parent) != assigneeId
            : !placed.Task.IsMilestone;
    }

    public Task<AssignmentChangeResult> ForwardAsync(SendToTeamForm form, CancellationToken cancellationToken) =>
        ForwardAsync(form, actor.Kind == ActorKind.Person ? shifts.IssueTicket(form.IsNoticeHeld) : null, cancellationToken);

    public Task ChangeAsync(TaskHandIntentionBase intention, CancellationToken cancellationToken) =>
        intention switch
        {
            TaskHandIntentionBase.HandOff handOff => HandOffAsync(handOff.Form, cancellationToken),
            TaskHandIntentionBase.Return returned => ReturnAsync(returned.Form, cancellationToken),
            TaskHandIntentionBase.Forward forward => ForwardAsync(forward.Form, null, cancellationToken),
            TaskHandIntentionBase.Claim claim => ClaimAsync(claim, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(intention)),
        };

    /// <summary>Whether <paramref name="task" /> is with the person, or with nobody in the team, <paramref name="form" /> asks for.</summary>
    private static bool IsWhereAsked(TaskItem task, AssignTaskForm form) =>
        form.PersonId is { } personId ? task.AssigneeId == personId : task.AssigneeId is null && task.AssigneeTeamId == form.TeamId;

    /// <summary>Assigns a task as <paramref name="request" /> asks, with the Due date and the shifts that come with it.</summary>
    private async Task<AssignmentChangeResult> AssignAsync(AssignmentRequest request, CancellationToken cancellationToken)
    {
        AssignTaskForm form = request.Form;
        RefusalRules.Enforce(form);
        AssignmentChangeResult result = AssignmentChangeResult.NONE;
        await shifts.ChangeWithDependentsAsync(new ShiftRoots([form.TaskId], () => MayShiftDependentsAsync(form, cancellationToken)), downstream => changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (actor.Rule is not null && IsWhereAsked(task, form))
                return;

            (bool isInIntake, long? teamIdBefore) = (task.IsInIntake, task.AssigneeTeamId);
            AssignmentPlacement placement = await PlaceAsync(task, form, cancellationToken);
            if (request.IsInSelection && form.PersonId is not null && placement.AssigneeId is null)
                throw new RefusedException(Refusal.AssigneeOnlySuggested);

            if (actor.IsAgent && placement.AssigneeId is not null)
                AgentDueDate.Require(isInIntake, form.DueDate);

            if (isInIntake && placement.AssigneeId is not null)
                RequireDueDate(task, form);

            if (await requirement.FindRequiredFormsAsync(task, placement, cancellationToken) is { Count: > 0 } forms)
                throw request.IsInSelection ? new RefusedException(Refusal.FormRequiredOneByOne) : new FormRequiredException(forms);

            AssignmentTrace? trace = !request.IsInSelection && actor.Kind == ActorKind.Person && (request.SharedTicket ?? shifts.IssueTicket(form.IsNoticeHeld)) is { } ticket ? StartTrace(task, ticket) : null;

            DateChangeResult? dateResult = null;
            if (placement.AssigneeId is not null)
                dateResult = await ApplyDirectAssignmentAsync(task, new DirectAssignment(placement, form.DueDate, isInIntake) { StartDate = form.StartDate, Downstream = downstream, Trace = trace }, cancellationToken);
            else
                await ApplyIntakeArrivalAsync(task, new IntakeArrival(placement, trace), cancellationToken);

            if (actor.Rule is not null && (task.AssigneeId is not null || task.AssigneeTeamId != teamIdBefore))
                await gathered.TakeBackArrivalAsync(task.Id, cancellationToken);

            result = await FinishAssignmentAsync(new AssignmentOutcome(task, trace, dateResult, request.SharedTicket is not null), cancellationToken);
        }, cancellationToken), cancellationToken);
        return result;
    }

    /// <summary>Whether <paramref name="task" /> may go to a person of the team with <paramref name="teamId" />: a closed one stays in its own team, unless that is retired.</summary>
    private static bool MayMoveTo(TaskItem task, long teamId) => !task.IsClosed || teamId == task.AssigningTeamId;

    /// <summary>Refuses to assign <paramref name="task" /> out of an Intake as <paramref name="form" /> asks when that leaves it without a Due date, unless a Rule does.</summary>
    private void RequireDueDate(TaskItem task, AssignTaskForm form)
    {
        if (actor.Rule is null && form.DueDate is null && new AcceptDates(task.RequestedDate, task.DueDate, IsRepeatCopy: false).IsDueDateNeeded)
            throw new RefusedException(Refusal.IntakeAssignmentNeedsDueDate);
    }

    /// <summary>The Due date <paramref name="task" /> gets when it is accepted from Intake with none named; null for none.</summary>
    private static DateOnly? DueWhenAccepted(TaskItem task, bool isRepeatCopy) => new AcceptDates(task.RequestedDate, task.DueDate, isRepeatCopy).DueDateWhenNoneNamed;

    /// <summary>The ids of the teams the Actor assigns in.</summary>
    private async Task<long[]> ReadAssigningTeamsAsync(CancellationToken cancellationToken) =>
        [.. await ReadTeamsWhereAsync(attempt => AssignmentRule.MayAssign(attempt.Assigner, attempt.IsLeadOnly), cancellationToken)];

    /// <summary>The ids of the teams where <paramref name="isAllowed" /> says yes to an attempt of the Actor to assign, with nobody named.</summary>
    private async Task<IReadOnlyList<long>> ReadTeamsWhereAsync(Func<AssignmentAttempt, bool> isAllowed, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await actor.ReadStandingAsync(cancellationToken);
        List<long> leadOnly = await db.Teams.Where(team => team.IsLeadOnly).Select(team => team.Id).ToListAsync(cancellationToken);
        return tree.TeamIds.Where(id => isAllowed(new AssignmentAttempt(tree.RightsIn(id, standing), leadOnly.Contains(id), null))).ToArray();
    }

    /// <summary>The trace of an assignment of <paramref name="task" />, whose record holds how it stands before and is added to be saved with it.</summary>
    private AssignmentTrace StartTrace(TaskItem task, DateChangeTicket ticket)
    {
        AssignmentChange record = new()
        {
            Token = ticket.Token,
            TaskId = task.Id,
            ActorId = ticket.ActorId,
            ExpiresAt = ticket.ExpiresAt,
            AssigneeIdBefore = task.AssigneeId,
            AssigneeTeamIdBefore = task.AssigneeTeamId,
            SuggestedAssigneeIdBefore = task.SuggestedAssigneeId,
            LastAssignedByIdBefore = task.LastAssignedById,
            AssignedAtBefore = task.AssignedAt,
            IntakeEnteredAtBefore = task.IntakeEnteredAt,
            TriageTargetRemindedAtBefore = task.TriageTargetRemindedAt,
            RequesterIdBefore = task.RequesterId,
            QuestionAskerBefore = task.QuestionAsker,
            StartDateBefore = task.StartDate,
            IsClosed = task.IsClosed,
            IsMilestone = task.IsMilestone,
            IsNoticeHeld = ticket.IsNoticeHeld,
        };
        db.AssignmentChanges.Add(record);
        return new AssignmentTrace(record, ticket);
    }

    private async Task<AssignmentChangeResult> FinishAssignmentAsync(AssignmentOutcome outcome, CancellationToken cancellationToken)
    {
        if (outcome.Trace is not { } trace)
            return AssignmentChangeResult.WithoutUndo(outcome.Dates);

        TaskItem task = outcome.Task;
        AssignmentChange record = trace.Record;
        bool hasAssignmentChanged = task.AssigneeId != record.AssigneeIdBefore
                                    || task.AssigneeTeamId != record.AssigneeTeamIdBefore
                                    || task.SuggestedAssigneeId != record.SuggestedAssigneeIdBefore
                                    || task.IntakeEnteredAt != record.IntakeEnteredAtBefore
                                    || task.RequesterId != record.RequesterIdBefore;
        if (!hasAssignmentChanged)
            db.AssignmentChanges.Remove(record);

        if (!hasAssignmentChanged && outcome.Dates is null)
            return AssignmentChangeResult.NONE;

        if (hasAssignmentChanged)
        {
            record.AssigneeIdAfter = task.AssigneeId;
            record.AssigneeTeamIdAfter = task.AssigneeTeamId;
            record.SuggestedAssigneeIdAfter = task.SuggestedAssigneeId;
            record.RequesterIdAfter = task.RequesterId;
            record.QuestionAskerAfter = task.QuestionAsker;
            record.AddedFollowerIds = trace.AddedFollowerIds.Distinct().ToArray();
            await changes.SaveSoFarAsync(cancellationToken);
            record.ActivityIds = trace.Entries.Select(entry => entry.Id).ToArray();
            record.AddedHandOffId = trace.AddedHandOff?.Id;
            if (!outcome.HasSharedTicket && outcome.Dates is null)
                await jobs.EnqueueAtAsync(new TaskUndoExpiry(trace.Ticket.Token), trace.Ticket.ExpiresAt, cancellationToken);
        }

        string? assigneeName = task.AssigneeId is { } assigneeId ? await PersonNameAsync(assigneeId, cancellationToken) : null;
        string? teamName = task.AssigneeTeamId is { } teamId ? await TeamNameAsync(teamId, cancellationToken) : null;
        string? suggestedName = task.SuggestedAssigneeId is { } suggestedId ? await PersonNameAsync(suggestedId, cancellationToken) : null;
        return AssignmentChangeResult.From(task, new AssignmentChangeReadout(trace.Ticket.Token, trace.Ticket.ExpiresAt, assigneeName, teamName, suggestedName, outcome.Dates));
    }

    /// <summary>Whether the dates <paramref name="form" /> names may shift dependents: any Start date, a Due date later than the task's, or one for a task without. Refuses a task the caller may not read when it names one.</summary>
    private async Task<bool> MayShiftDependentsAsync(AssignTaskForm form, CancellationToken cancellationToken)
    {
        if (form.StartDate is null && form.DueDate is null)
            return false;

        DateOnly? current = (await tasks.RequireReadAsync(form.TaskId, cancellationToken)).DueDate;
        return form.StartDate is not null || current is null || form.DueDate > current;
    }

    private async Task HandOffAsync(SendToTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (!AssignmentRule.MayPassOn(task.AssigneeId, actor.PersonId))
                throw new RefusedException(Refusal.HandOffNotAllowed);

            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotHandedOff);

            if (teamId == task.AssigneeTeamId)
                throw new RefusedException(Refusal.AlreadyInThatTeam);

            await RequireTeamInUseAsync(teamId, cancellationToken);
            await ApplyIntakeArrivalAsync(task, new IntakeArrival(new AssignmentPlacement(teamId)), cancellationToken);
        }, cancellationToken);
    }

    private async Task ReturnAsync(ReturnTaskForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (!AssignmentRule.MayPassOn(task.AssigneeId, actor.PersonId))
                throw new RefusedException(Refusal.NotTheAssignee);

            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReturned);

            long teamId = task.AssigningTeamId;
            activity.Record(task, new ActivityChange(ActivityKind.ReturnedToIntake, To: form.Note.Trim(), TargetId: teamId) { AssigneeTeamId = teamId });
            if (task.IsMilestone)
            {
                task.Place(new AssignmentPlacement(teamId), clock.GetUtcNow());
                return;
            }

            await notices.ProduceReturnedAsync(task, teamId, cancellationToken);
            activity.RecordStartMoved(task, task.SendToIntake(teamId, clock.GetUtcNow()));
        }, cancellationToken);
    }

    /// <summary>Moves an Intake item to the Intake of the team <paramref name="form" /> names, offering Undo when <paramref name="ticket" /> is given.</summary>
    private async Task<AssignmentChangeResult> ForwardAsync(SendToTeamForm form, DateChangeTicket? ticket, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long teamId = form.TeamId!.Value;
        AssignmentChangeResult result = AssignmentChangeResult.NONE;
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            if (!task.IsInIntake)
                throw new RefusedException(Refusal.NotInIntake);

            if (!await triage.MayTriageAsync(task, cancellationToken))
                throw new RefusedException(Refusal.TriageNotAllowed);

            if (teamId == task.AssigneeTeamId)
                throw new RefusedException(Refusal.AlreadyInThatIntake);

            await RequireTeamInUseAsync(teamId, cancellationToken);
            AssignmentTrace? trace = ticket is { } issued ? StartTrace(task, issued) : null;
            await ApplyIntakeArrivalAsync(task, new IntakeArrival(new AssignmentPlacement(teamId), trace), cancellationToken);
            if (actor.Rule is not null)
                await gathered.TakeBackArrivalAsync(task.Id, cancellationToken);

            result = await FinishAssignmentAsync(new AssignmentOutcome(task, trace, null, false), cancellationToken);
        }, cancellationToken);
        return result;
    }

    private async Task ClaimAsync(TaskHandIntentionBase.Claim claim, CancellationToken cancellationToken)
    {
        await changes.ChangeTaskAsReaderAsync(claim.TaskId, async task =>
        {
            if (actor.PersonId is not { } claimerId)
                throw new RefusedException(Refusal.ClaimNotAllowed);

            await HoldPersonAsync(claimerId, cancellationToken);
            if (!task.IsInIntake)
                throw new RefusedException(Refusal.NotInIntake);

            if (!await triage.MayClaimAsync(task, cancellationToken))
                throw new RefusedException(Refusal.ClaimNotAllowed);

            if (actor.IsAgent)
                AgentDueDate.Require(isTakenFromIntake: true, claim.DueDate);

            await ApplyDirectAssignmentAsync(task, new DirectAssignment(new AssignmentPlacement(task.AssigneeTeamId!.Value, claimerId), claim.DueDate, true), cancellationToken);
        }, cancellationToken);
    }

    private async Task<DateChangeResult?> ApplyDirectAssignmentAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = assignment.Placement;
        AssignmentTrace? trace = assignment.Trace;
        long assigneeId = placement.AssigneeId!.Value;
        if (task is { IsOutside: true, IsClosed: false, IsMilestone: false } && assigneeId != actor.PersonId)
            await NameRequesterAsync(task, new IntakeArrival(placement, trace), cancellationToken);

        bool isHandOff = await RecordHandOffAsync(task, new IntakeArrival(placement, trace), cancellationToken);
        if (assigneeId != task.AssigneeId)
        {
            task.NoteAssigner(actor.PersonId, assigneeId);
            TaskActivity entry = activity.Record(task, new ActivityChange(ActivityKind.Assigned, TargetId: assigneeId) { AssigneeTeamId = placement.TeamId });
            trace?.Entries.Add(entry);
            if (await FollowAsync(task, assigneeId, cancellationToken))
                trace?.AddedFollowerIds.Add(assigneeId);

            if (trace is { Ticket.IsNoticeHeld: true })
                trace.Record.HeldAssignedToPersonId = assigneeId;
            else
                await notices.ProduceAssignedAsync(task, assigneeId, cancellationToken);

            await TellGivenAsync(task, new IntakeArrival(placement, trace), cancellationToken);
        }
        else if (!isHandOff && task.AssigneeTeamId is { } fromTeamId && fromTeamId != placement.TeamId)
        {
            TaskActivity entry = actor.PersonId == assigneeId
                ? await RecordHandedOffActivityAsync(task, placement, cancellationToken)
                : activity.Record(task, new ActivityChange(ActivityKind.AssignedToTeam, null, await TeamNameAsync(placement.TeamId, cancellationToken), placement.TeamId) { AssigneeId = assigneeId, AssigneeTeamId = placement.TeamId });
            trace?.Entries.Add(entry);
        }

        await RequireDateChangeAllowedAsync(task, assignment, cancellationToken);
        task.Place(placement, clock.GetUtcNow());
        task.LeaveIntake();
        return await ApplyDatesOnAssignAsync(task, assignment, cancellationToken);
    }

    private async Task RequireDateChangeAllowedAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        bool isDueMoved = assignment.DueDate is { } due && due != task.DueDate;
        bool isStartMoved = assignment.StartDate is { } start && start != task.StartDate;
        if (assignment.IsInIntake || (!isDueMoved && !isStartMoved))
            return;

        await tasks.RequireMayChangeDatesAsync(task, cancellationToken);
    }

    /// <summary>Gives the task the dates the assignment names, the Due date by default when accepting from Intake; answers the Date change that can be undone, or null.</summary>
    private async Task<DateChangeResult?> ApplyDatesOnAssignAsync(TaskItem task, DirectAssignment assignment, CancellationToken cancellationToken)
    {
        DateOnly? due = assignment.DueDate;
        if (due is null && assignment.IsInIntake)
            due = DueWhenAccepted(task, await db.IsRepeatCopyAsync(task.Id, cancellationToken));

        if (due is null && assignment.StartDate is null)
            return null;

        DateChangeResult moved = await moves.MoveAsync(new DueDateMove(task, assignment.IsInIntake ? DueDateMoveKind.Accepting : DueDateMoveKind.ByHand)
        {
            Due = due is null ? null : new DateUpdate(due),
            Start = assignment.StartDate is { } start ? new DateUpdate(start) : null,
            Ticket = assignment.Trace?.Ticket,
            Downstream = assignment.Downstream,
        }, cancellationToken);
        return moved.UndoToken is null ? null : moved;
    }

    private async Task ApplyIntakeArrivalAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken)
    {
        AssignmentPlacement placement = arrival.Placement;
        AssignmentTrace? trace = arrival.Trace;
        bool isForward = task.IsInIntake && task.AssigneeTeamId != placement.TeamId;
        if (isForward)
            placement = placement with { SuggestedAssigneeId = placement.SuggestedAssigneeId ?? task.SuggestedAssigneeId };

        if (!task.WouldLandIn(placement.TeamId))
        {
            if (task.SuggestedAssigneeId != placement.SuggestedAssigneeId)
                task.Place(placement, clock.GetUtcNow());

            return;
        }

        if (task.IsMilestone || task.IsClosed)
        {
            await PlaceOutsideIntakeAsync(task, new IntakeArrival(placement, trace), cancellationToken);
            return;
        }

        await NameRequesterAsync(task, new IntakeArrival(placement, trace), cancellationToken);
        if (!await RecordHandOffAsync(task, new IntakeArrival(placement, trace), cancellationToken))
        {
            string? from = isForward ? await TeamNameAsync(task.AssigneeTeamId!.Value, cancellationToken) : null;
            ActivityKind kind = isForward ? ActivityKind.Forwarded : ActivityKind.AssignedToTeam;
            TaskActivity entry = activity.Record(task, new ActivityChange(kind, from, await TeamNameAsync(placement.TeamId, cancellationToken), placement.TeamId) { AssigneeTeamId = placement.TeamId });
            trace?.Entries.Add(entry);
        }

        if (trace is { Ticket.IsNoticeHeld: true })
            trace.Record.HeldLandedInTeamId = placement.TeamId;
        else
            await notices.ProduceLandedAsync(task, placement.TeamId, cancellationToken);

        await TellGivenAsync(task, new IntakeArrival(placement, trace), cancellationToken);
        task.Place(placement, clock.GetUtcNow());
        DateMove dropped = task.EnterIntake(clock.GetUtcNow(), shouldKeepAge: isForward);
        if (dropped.IsMoved && trace is not null)
            trace.Record.DidDropStartDate = true;

        if (activity.RecordStartMoved(task, dropped) is { } startEntry)
            trace?.Entries.Add(startEntry);
    }

    /// <summary>Tells those concerned that <paramref name="task" /> goes where <paramref name="arrival" /> says, unless its notices are held.</summary>
    private Task TellGivenAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken) =>
        arrival.Trace is { Ticket.IsNoticeHeld: true } ? Task.CompletedTask : notices.ProduceGivenAsync(GivenTask.Of(task, arrival.Placement), cancellationToken);

    /// <summary>Makes whoever sends <paramref name="task" />, which has no Requester yet, to the team <paramref name="arrival" /> names its Requester and Follower: the Actor, else its creator; for an Outside request only a person who sends it to another team.</summary>
    private async Task NameRequesterAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken)
    {
        if (task.RequesterId is not null || (task.IsOutside && (actor.PersonId is null || arrival.Placement.TeamId == task.AssigningTeamId)))
            return;

        if ((actor.PersonId ?? await db.CreatorIdsOf(task.Id).FirstOrDefaultAsync(cancellationToken)) is not { } requesterId)
            return;

        task.RequesterId = requesterId;
        if (await FollowAsync(task, requesterId, cancellationToken))
            arrival.Trace?.AddedFollowerIds.Add(requesterId);
    }

    /// <summary>Gives the Milestone or closed task to the team <paramref name="arrival" /> names with no person, belonging to that team without landing in its Intake.</summary>
    private async Task PlaceOutsideIntakeAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken)
    {
        if (!await RecordHandOffAsync(task, arrival, cancellationToken))
        {
            TaskActivity entry = activity.Record(task, new ActivityChange(ActivityKind.AssignedToTeam, null, await TeamNameAsync(arrival.Placement.TeamId, cancellationToken), arrival.Placement.TeamId) { AssigneeTeamId = arrival.Placement.TeamId });
            arrival.Trace?.Entries.Add(entry);
        }

        await TellGivenAsync(task, arrival, cancellationToken);
        task.Place(task.IsMilestone ? arrival.Placement with { SuggestedAssigneeId = null } : arrival.Placement, clock.GetUtcNow());
    }

    private async Task<AssignmentPlacement> PlaceInTeamAsync(long teamId, AssignTaskForm form, CancellationToken cancellationToken)
    {
        if (!await MayAssignAsync(teamId, cancellationToken) && !await MaySendAsRuleAsync(teamId, cancellationToken))
            throw new RefusedException(Refusal.AssignmentNotAllowed);

        if (form.TeamId is { } namedId)
            await RequireTeamInUseAsync(namedId, cancellationToken);

        if (form.PersonId is { } personId)
            return await PlacePersonAsync(new AssigneeWish(teamId, personId, form.TeamId), cancellationToken);

        if (form.TeamId is not { } destination)
            throw new RefusedException(Refusal.UnknownPerson);

        return new AssignmentPlacement(destination);
    }

    /// <summary>Whether the Actor is a Rule of a project of <paramref name="teamId" />, which sends that team's tasks to an Intake also where only leads assign.</summary>
    private async Task<bool> MaySendAsRuleAsync(long teamId, CancellationToken cancellationToken) =>
        actor.Rule is not null && (await actor.RightsInAsync(teamId, cancellationToken)).Role == TeamRole.Member;

    private async Task<AssignmentPlacement> PlacePersonAsync(AssigneeWish wanted, CancellationToken cancellationToken)
    {
        PersonPlace found = await FindPlaceAsync(wanted, cancellationToken);
        if (!found.IsActive)
            throw new RefusedException(Refusal.UnknownPerson);

        return found.Placement ?? throw new RefusedException(found.HasSeat ? Refusal.GuestCannotBeAssigned : Refusal.AssigneeNotInTeam);
    }

    /// <summary>
    ///     Where a task goes that <paramref name="wish" /> wants done by a person, whose teams and account it holds: to the person when the Actor may assign them, else to the Intake
    ///     of the first of their teams they are no Guest in, with them as Suggested assignee.
    /// </summary>
    private Task<PersonPlace> FindPlaceAsync(AssigneeWish wish, CancellationToken cancellationToken) => reads.OnceAsync(wish, () => ReadPlaceAsync(wish, cancellationToken));

    private async Task<PersonPlace> ReadPlaceAsync(AssigneeWish wish, CancellationToken cancellationToken)
    {
        await HoldPersonAsync(wish.PersonId, cancellationToken);
        if (!await db.People.AnyAsync(person => person.Id == wish.PersonId && person.DeactivatedAt == null, cancellationToken))
            return new PersonPlace(false, false, null);

        List<TeamMembership> seats = await ReadSeatsAsync(wish, cancellationToken);
        if (await MayAssignAsync(wish.TaskTeamId, cancellationToken) && await FindAssignableSeatAsync(seats, cancellationToken) is { } assignable)
            return new PersonPlace(true, true, new AssignmentPlacement(assignable.TeamId, wish.PersonId));

        TeamMembership? receiving = seats.FirstOrDefault(seat => seat.Role != TeamRole.Guest);
        return new PersonPlace(true, seats.Count > 0, receiving is null ? null : new AssignmentPlacement(receiving.TeamId, SuggestedAssigneeId: wish.PersonId));
    }

    /// <summary>The seats of the person <paramref name="wish" /> names, in the team named with them or in every team, in placing order.</summary>
    private Task<List<TeamMembership>> ReadSeatsAsync(AssigneeWish wish, CancellationToken cancellationToken)
    {
        IQueryable<TeamMembership> theirs = db.TeamMemberships.AsNoTracking()
            .Where(membership => membership.PersonId == wish.PersonId && (wish.NamedTeamId == null || membership.TeamId == wish.NamedTeamId));
        return theirs.InPlacingOrder(wish.TaskTeamId).ToListAsync(cancellationToken);
    }

    /// <summary>The first of <paramref name="seats" /> in which the Actor may assign its person; null for none.</summary>
    private async Task<TeamMembership?> FindAssignableSeatAsync(IReadOnlyList<TeamMembership> seats, CancellationToken cancellationToken)
    {
        foreach (TeamMembership seat in seats)
        {
            if (AssignmentRule.Check(await AttemptAsync(seat.TeamId, seat.Role, cancellationToken)) is null)
                return seat;
        }

        return null;
    }

    /// <summary>
    ///     <paramref name="placement" />, or for a task in an Intake the Actor does not triage the Intake of its team with the person as Suggested assignee, refusing one in the same team. A Rule assigns
    ///     out of the Intake of its project's team wherever it may assign there.
    /// </summary>
    private async Task<AssignmentPlacement> KeepWaitingUnlessTriagedAsync(TaskItem task, AssignmentPlacement placement, CancellationToken cancellationToken)
    {
        if (placement.AssigneeId is null || !task.IsInIntake || actor.Rule is not null || await triage.MayTriageAsync(task, cancellationToken))
            return placement;

        if (placement.TeamId == task.AssigneeTeamId)
            throw new RefusedException(Refusal.TriageNotAllowed);

        return new AssignmentPlacement(placement.TeamId, SuggestedAssigneeId: placement.AssigneeId);
    }

    private async Task<bool> RecordHandOffAsync(TaskItem task, IntakeArrival arrival, CancellationToken cancellationToken)
    {
        if (actor.PersonId is not { } personId || !task.IsHandOff(personId, arrival.Placement))
            return false;

        long fromId = task.AssigneeTeamId!.Value;
        if (await FollowAsync(task, personId, cancellationToken))
            arrival.Trace?.AddedFollowerIds.Add(personId);

        HandOff handOff = new() { PersonId = personId, TeamId = fromId };
        task.HandOffs.Add(handOff);
        if (arrival.Trace is not null)
            arrival.Trace.AddedHandOff = handOff;

        TaskActivity entry = await RecordHandedOffActivityAsync(task, arrival.Placement, cancellationToken);
        arrival.Trace?.Entries.Add(entry);
        return true;
    }

    private async Task<TaskActivity> RecordHandedOffActivityAsync(TaskItem task, AssignmentPlacement to, CancellationToken cancellationToken)
    {
        long toTeamId = to.TeamId;
        long fromId = task.AssigneeTeamId!.Value;
        return activity.Record(task, new ActivityChange(ActivityKind.HandedOff, await TeamNameAsync(fromId, cancellationToken), await TeamNameAsync(toTeamId, cancellationToken), toTeamId) { AssigneeId = to.AssigneeId, AssigneeTeamId = toTeamId });
    }

    /// <summary>Adds <paramref name="personId" /> as a follower of <paramref name="task" /> when not already following; answers whether they were added.</summary>
    private async Task<bool> FollowAsync(TaskItem task, long personId, CancellationToken cancellationToken)
    {
        if (await db.TaskFollowers.FindAsync([task.Id, personId], cancellationToken) is not null)
            return false;

        db.TaskFollowers.Add(new TaskFollower { TaskId = task.Id, PersonId = personId });
        return true;
    }

    /// <summary>Keeps the teams and account of the person with <paramref name="personId" /> from changing until the open change ends.</summary>
    private Task HoldPersonAsync(long personId, CancellationToken cancellationToken) =>
        reads.HoldOnceAsync((nameof(Person), personId), () => db.HoldPersonSharedAsync(personId, cancellationToken));

    private Task RequireTeamInUseAsync(long teamId, CancellationToken cancellationToken) =>
        reads.HoldOnceAsync((nameof(Team), teamId), () => db.RequireTeamInUseAsync(teamId, cancellationToken));

    private Task<bool> IsRetiredAsync(long teamId, CancellationToken cancellationToken) =>
        reads.OnceAsync((nameof(Team.IsRetired), teamId), () => db.IsTeamRetiredAsync(teamId, cancellationToken));

    private async Task<AssignmentAttempt> AttemptAsync(long teamId, TeamRole? assigneeRole, CancellationToken cancellationToken)
    {
        TeamRights assigner = await actor.RightsInAsync(teamId, cancellationToken);
        bool isLeadOnly = await reads.OnceAsync((nameof(Team.IsLeadOnly), teamId),
            () => db.Teams.Where(team => team.Id == teamId).Select(team => team.IsLeadOnly).SingleAsync(cancellationToken));
        return new AssignmentAttempt(assigner, isLeadOnly, assigneeRole);
    }

    private Task<string> TeamNameAsync(long teamId, CancellationToken cancellationToken) =>
        reads.OnceAsync((nameof(Team), teamId), () => db.Teams.Where(team => team.Id == teamId).Select(team => team.Name).SingleAsync(cancellationToken));

    private Task<string> PersonNameAsync(long personId, CancellationToken cancellationToken) =>
        db.People.Where(person => person.Id == personId).Select(person => person.Name).SingleAsync(cancellationToken);

    /// <summary>What an assignment finished with, to persist its undo record and build its result.</summary>
    private readonly record struct AssignmentOutcome(TaskItem Task, AssignmentTrace? Trace, DateChangeResult? Dates, bool HasSharedTicket);

    /// <summary>What assigning a task asks, and the ticket it shares with a Date change made in the same move; null for one of its own.</summary>
    private readonly record struct AssignmentRequest(AssignTaskForm Form, DateChangeTicket? SharedTicket)
    {
        /// <summary>Whether the task is assigned with the others of a Selection, which offers no Undo and never only suggests a person.</summary>
        public bool IsInSelection { get; init; }
    }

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
        /// <summary>The Start date the assignment names; null for none.</summary>
        public DateOnly? StartDate { get; init; }

        /// <summary>The tasks downstream of the task that the change already holds; null when it holds only the task.</summary>
        public HeldDownstream? Downstream { get; init; }

        /// <summary>The trace recording what the assignment changed; null when the action offers no Undo.</summary>
        public AssignmentTrace? Trace { get; init; }
    }

    /// <summary>A team placement with the trace recording what an undoable assignment changes.</summary>
    private readonly record struct IntakeArrival(AssignmentPlacement Placement, AssignmentTrace? Trace = null);

    /// <summary>Whether a person is active, whether they have a seat in the teams looked in, and where a task for them goes; null for nowhere.</summary>
    private readonly record struct PersonPlace(bool IsActive, bool HasSeat, AssignmentPlacement? Placement);
}
