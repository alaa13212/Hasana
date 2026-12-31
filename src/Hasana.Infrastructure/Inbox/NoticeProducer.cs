using Hasana.Domain.AccessRequests;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Shifting;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeProducer(HasanaDbContext db, IGatheredNotices gathered, IDependencyConflicts conflicts, IChangeActor actor, ISharedReads reads, TimeProvider clock) : INoticeProducer
{
    public async Task ProduceAgentConnectedAsync(AgentConnection connection, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.AgentConnected, ActorId = connection.PersonId, AgentConnection = connection, At = connection.ConnectedAt };
        Person person = await db.People.AsNoTracking().SingleAsync(candidate => candidate.Id == connection.PersonId, cancellationToken);
        gathered.Add(notice, [person]);
    }

    public Task ProduceCrawlEndedAsync(CrawlEnding ending, CancellationToken cancellationToken) =>
        ProduceToAdminsAsync(new Notice { Kind = ending.Kind, ActorId = ending.StarterId, RefusedItems = ending.RefusedItems > 0 ? ending.RefusedItems : null, At = clock.GetUtcNow() }, cancellationToken);

    public Task ProduceImportEndedAsync(ImportEnding ending, CancellationToken cancellationToken) =>
        ProduceToAdminsAsync(new Notice { Kind = ending.Kind, ActorId = ending.StarterId, At = clock.GetUtcNow() }, cancellationToken);

    public async Task ProduceMappingAwaitsSignOffAsync(MappingAwaiting awaiting, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<Delivery> deliveries = awaiting.RowsBySigner.GroupBy(signer => signer.Value, signer => signer.Key)
            .Select(group => new Delivery(new Notice { Kind = NoticeKind.MappingAwaitsSignOff, ActorId = awaiting.ActorId, MappingRows = group.Key, At = now }, group.ToArray(), awaiting.ShouldIncludeActor))
            .ToList();
        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceMappingSentBackAsync(MappingSentBack sentBack, CancellationToken cancellationToken)
    {
        long[] admins = await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).Select(person => person.Id).ToArrayAsync(cancellationToken);
        Notice notice = new() { Kind = NoticeKind.MappingSentBack, ActorId = sentBack.SignerId, AsanaProjectId = sentBack.ProjectId, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, admins)], cancellationToken);
    }

    public async Task ProduceFileInfectedAsync(Attachment file, CancellationToken cancellationToken)
    {
        if (file.AddedById is not { } adderId)
            return;

        Notice notice = new() { Kind = NoticeKind.FileInfected, ActorId = adderId, TaskId = file.TaskId, ProjectId = file.ProjectId, FileName = file.Name, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [adderId], ShouldIncludeActor: true)], cancellationToken);
    }

    public Task ProduceNamedOwnerAsync(long projectId, long personId, CancellationToken cancellationToken) =>
        ProduceForAsync(new Notice { Kind = NoticeKind.NamedProjectOwner, ActorId = actor.RequirePersonId(), ProjectId = projectId, At = clock.GetUtcNow() }, personId, cancellationToken);

    public Task ProduceAddedToProjectAsync(long projectId, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken) =>
        DeliverAsync([new Delivery(new Notice { Kind = NoticeKind.AddedToProject, ActorId = actor.RequirePersonId(), ProjectId = projectId, At = clock.GetUtcNow() }, personIds.ToArray())], cancellationToken);

    public Task ProduceAddedToPortfolioAsync(long portfolioId, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken) =>
        DeliverAsync([new Delivery(new Notice { Kind = NoticeKind.AddedToPortfolio, ActorId = actor.RequirePersonId(), PortfolioId = portfolioId, At = clock.GetUtcNow() }, personIds.ToArray())], cancellationToken);

    public Task ProduceNamedGoalOwnerAsync(long goalId, long personId, CancellationToken cancellationToken) =>
        ProduceForAsync(new Notice { Kind = NoticeKind.NamedGoalOwner, ActorId = actor.RequirePersonId(), GoalId = goalId, At = clock.GetUtcNow() }, personId, cancellationToken);

    public Task ProduceAddedToGoalAsync(long goalId, IReadOnlyCollection<long> personIds, CancellationToken cancellationToken) =>
        DeliverAsync([new Delivery(new Notice { Kind = NoticeKind.AddedToGoal, ActorId = actor.RequirePersonId(), GoalId = goalId, At = clock.GetUtcNow() }, personIds.ToArray())], cancellationToken);

    public Task ProduceGoalClosedAsync(Goal goal, GoalStatus result, CancellationToken cancellationToken) =>
        ProduceToGoalOwnerAsync(goal, new Notice { Kind = NoticeKind.GoalClosed, ActorId = actor.RequirePersonId(), GoalId = goal.Id, At = clock.GetUtcNow(), GoalResult = result }, cancellationToken);

    public Task ProduceGoalReopenedAsync(Goal goal, CancellationToken cancellationToken) =>
        ProduceToGoalOwnerAsync(goal, new Notice { Kind = NoticeKind.GoalReopened, ActorId = actor.RequirePersonId(), GoalId = goal.Id, At = clock.GetUtcNow() }, cancellationToken);

    public Task ProduceGoalDeletedAsync(Goal goal, CancellationToken cancellationToken) =>
        ProduceToGoalOwnerAsync(goal, new Notice { Kind = NoticeKind.GoalDeleted, ActorId = actor.RequirePersonId(), GoalName = goal.Name, At = clock.GetUtcNow() }, cancellationToken);

    public async Task ProduceGoalReminderAsync(Goal goal, NoticeKind kind, CancellationToken cancellationToken)
    {
        long[] recipients = goal.OwnerId is { } ownerId ? [ownerId] : await db.ReadRoutersOrAdminsAsync(goal.TeamId, exceptPersonId: null, cancellationToken);
        Notice notice = new() { Kind = kind, ActorId = null, ShouldWaitForReminderHour = true, GoalId = goal.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceGoalStatusUpdateMentionsAsync(GoalStatusUpdateMentions mentions, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedInGoalStatusUpdate, ActorId = actor.RequirePersonId(), GoalId = mentions.GoalId, At = clock.GetUtcNow() };
        long[] told = mentions.ToldId is { } toldId ? [toldId] : [];
        await DeliverAsync(await MentionDeliveriesAsync(new Mentioning(notice, mentions.Mentioned, told), cancellationToken), cancellationToken);
    }

    public async Task ProduceAccessRequestedAsync(AccessRequest request, long? teamId, CancellationToken cancellationToken)
    {
        long[] recipients = await db.ReadRoutersOrAdminsAsync(teamId, request.RequesterId, cancellationToken);
        Notice notice = new() { Kind = NoticeKind.AccessRequested, ActorId = request.RequesterId, AccessRequestId = request.Id, At = request.CreatedAt };
        await DeliverAsync([new Delivery(notice, recipients)], cancellationToken);
    }

    public Task ProduceAccessAnsweredAsync(AccessRequest request, CancellationToken cancellationToken)
    {
        bool isGranted = request.State == AccessRequestState.Granted;
        Notice notice = new()
        {
            Kind = isGranted ? NoticeKind.AccessGranted : NoticeKind.AccessDeclined,
            ActorId = actor.RequirePersonId(),
            AccessRequestId = request.Id,
            ProjectId = isGranted ? request.ProjectId : null,
            PortfolioId = isGranted ? request.PortfolioId : null,
            GoalId = isGranted ? request.GoalId : null,
            At = clock.GetUtcNow(),
        };
        return ProduceForAsync(notice, request.RequesterId, cancellationToken);
    }

    public async Task ProduceAssignedAsync(TaskItem task, long assigneeId, CancellationToken cancellationToken)
    {
        if (assigneeId == actor.PersonId)
            return;

        Notice notice = new() { Kind = NoticeKind.Assigned, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [assigneeId])], cancellationToken);
    }

    public Task ProduceLandedAsync(TaskItem task, long teamId, CancellationToken cancellationToken) =>
        ProducePlacedAsync([new PlacedTask(task, new AssignmentPlacement(teamId))], cancellationToken);

    public async Task ProduceReturnedAsync(TaskItem task, long teamId, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.ReturnedToIntake, ActorId = MakerId(), TaskId = task.Id, TeamId = teamId, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, (await ReadArrivalRecipientsAsync([teamId], cancellationToken))[teamId])], cancellationToken);
    }

    public async Task ProduceFormTaskUnassignedAsync(TaskItem task, Form form, CancellationToken cancellationToken)
    {
        long teamId = form.Project.TeamId;
        Notice notice = new() { Kind = NoticeKind.FormTaskUnassigned, ActorId = MakerId(), TaskId = task.Id, TeamId = teamId, FormId = task.IsOutside ? form.Id : null, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, await TeamLeadersOrAncestorLeadsAsync(teamId, exceptPersonId: null, cancellationToken))], cancellationToken);
    }

    public async Task ProduceFormFullAsync(Form form, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.FormFullToday, ActorId = null, TeamId = form.Project.TeamId, ProjectId = form.ProjectId, FormId = form.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, await TeamLeadersOrAncestorLeadsAsync(form.Project.TeamId, exceptPersonId: null, cancellationToken))], cancellationToken);
    }

    public Task ProduceTurnstileRefusedAsync(CancellationToken cancellationToken) =>
        ProduceToAdminsAsync(new Notice { Kind = NoticeKind.TurnstileRefused, ActorId = null, At = clock.GetUtcNow() }, cancellationToken);

    public Task ProduceSlackRefusedAsync(CancellationToken cancellationToken) =>
        ProduceToAdminsAsync(new Notice { Kind = NoticeKind.SlackRefused, ActorId = null, At = clock.GetUtcNow() }, cancellationToken);

    public Task ProduceDailyCheckBrokenAsync(DailyCheck check, CancellationToken cancellationToken) =>
        ProduceToAdminsAsync(new Notice { Kind = NoticeKind.DailyCheckBroken, ActorId = null, DailyCheck = check, At = clock.GetUtcNow() }, cancellationToken);

    public Task ProduceSlackLinkRefusedAsync(long personId, CancellationToken cancellationToken) =>
        ProduceForAsync(new Notice { Kind = NoticeKind.SlackLinkRefused, ActorId = null, At = clock.GetUtcNow() }, personId, cancellationToken);

    public async Task ProduceRuleBrokenAsync(Rule rule, CancellationToken cancellationToken)
    {
        NoticeKind kind = rule.Health == RuleHealth.Stops ? NoticeKind.RuleStopped : NoticeKind.RuleSkipsAction;
        Notice notice = new() { Kind = kind, ActorId = null, ProjectId = rule.ProjectId, TeamId = rule.TeamId, RuleId = rule.Id, At = clock.GetUtcNow() };
        if (rule.PersonId is { } personId)
        {
            await ProduceForAsync(notice, personId, cancellationToken);
            return;
        }

        await DeliverAsync([new Delivery(notice, await TeamLeadersOrAncestorLeadsAsync(rule.OwningTeamId, exceptPersonId: null, cancellationToken))], cancellationToken);
    }

    public async Task ProducePlacedAsync(IReadOnlyCollection<PlacedTask> placed, CancellationToken cancellationToken)
    {
        long[] teamIds = placed.Where(task => task.Placement.AssigneeId is null).Select(task => task.Placement.TeamId).Distinct().ToArray();
        Dictionary<long, long[]> told = await ReadArrivalRecipientsAsync(teamIds, cancellationToken);
        Notice notice = new() { Kind = NoticeKind.Assigned, ActorId = MakerId(), At = clock.GetUtcNow() };
        await DeliverAsync(placed.Select(task => task.Placement.AssigneeId is { } assigneeId
            ? new Delivery(notice with { TaskId = task.Task.Id }, [assigneeId])
            : new Delivery(notice with { Kind = NoticeKind.LandedInIntake, TaskId = task.Task.Id, TeamId = task.Placement.TeamId, FormId = task.OutsideFormId }, told[task.Placement.TeamId])).ToList(), cancellationToken);
    }

    public async Task ProduceDepartureAsync(Departure departure, CancellationToken cancellationToken)
    {
        bool hasLeftWork = await db.People.AnyAsync(person => person.Id == departure.PersonId && person.DeactivatedAt == null, cancellationToken)
                           && await db.Tasks.AnyAsync(task => task.AssigneeId == departure.PersonId && task.AssigneeTeamId == departure.TeamId && task.ClosedAt == null, cancellationToken);
        if (!hasLeftWork)
            return;

        Notice notice = new() { Kind = NoticeKind.LeftTeam, ActorId = departure.PersonId, TeamId = departure.TeamId, At = clock.GetUtcNow() };
        long[] told = (await TeamLeadersOrAncestorLeadsAsync(departure.TeamId, departure.PersonId, cancellationToken)).Where(personId => personId != actor.PersonId).ToArray();
        await DeliverAsync([new Delivery(notice, told)], cancellationToken);
    }

    public Task ProduceBlockingTasksAddedAsync(IReadOnlyCollection<Dependency> links, IReadOnlySet<Dependency> inConflict, CancellationToken cancellationToken) =>
        ProduceToOneEachAsync(links.Select(link => new OnePersonNotice(link.BlockedTask, inConflict.Contains(link) ? NoticeKind.BlockingTaskAddedInConflict : NoticeKind.BlockingTaskAdded, link.BlockedTask.AssigneeId)), cancellationToken);

    public Task ProduceBlockingTaskCompletedAsync(IReadOnlyCollection<TaskItem> blocked, CancellationToken cancellationToken) =>
        ProduceToOneEachAsync(blocked.Select(task => new OnePersonNotice(task, NoticeKind.BlockingTaskCompleted, task.AssigneeId)), cancellationToken);

    public Task ProduceExpectedChangedAsync(TaskItem task, CancellationToken cancellationToken) =>
        ProduceToOneAsync(new OnePersonNotice(task, NoticeKind.ExpectedDeliverablesChanged, task.AssigneeId), cancellationToken);

    public Task ProduceExpectedHandedOverAsync(LastHandedOver last, CancellationToken cancellationToken) =>
        ProduceToOneEachAsync(last.ToldIds.Select(personId => new OnePersonNotice(last.Task, NoticeKind.ExpectedDeliverablesHandedOver, personId) { By = last.By }), cancellationToken);

    public Task ProduceExpectedNotNeededAsync(ExpectedDeliverable expected, IReadOnlySet<long> askingPersonIds, CancellationToken cancellationToken) =>
        ProduceToOneEachAsync(askingPersonIds.Select(personId => new OnePersonNotice(expected.Task, NoticeKind.ExpectedDeliverableNotNeeded, personId) { Expected = expected.GoesBy }), cancellationToken);

    public Task ProduceExpectedFileInfectedAsync(InfectedHandOver infected, CancellationToken cancellationToken) =>
        ProduceToOneAsync(new OnePersonNotice(infected.Task, NoticeKind.ExpectedFileInfected, infected.Task.AssigneeId) { FileName = infected.File.Name, MissingExpected = infected.Missing }, cancellationToken);

    public async Task ProduceLeftInConflictAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        foreach (TaskItem task in await conflicts.AssignedInConflictAsync(taskIds, cancellationToken))
            await ProduceToOneAsync(new OnePersonNotice(task, NoticeKind.LeftInConflict, task.AssigneeId), cancellationToken);
    }

    public async Task ProduceHeldAsync(DateChange change, CancellationToken cancellationToken)
    {
        change.IsNoticeHeld = false;
        if (await db.Tasks.Include(row => row.Project).SingleOrDefaultAsync(row => row.Id == change.TaskId, cancellationToken) is { } task)
            await ProduceDueDateChangeAsync(task, DueDateNotice.From(change), cancellationToken);

        List<long> held = await db.Database.SqlQuery<long>($"""DELETE FROM held_conflicts WHERE token = {change.Token} RETURNING task_id AS "Value" """).ToListAsync(cancellationToken);
        await ProduceLeftInConflictAsync(held, cancellationToken);
    }

    public async Task ProduceHeldAsync(AssignmentChange change, CancellationToken cancellationToken)
    {
        change.IsNoticeHeld = false;
        if (await db.Tasks.Include(row => row.Project).SingleOrDefaultAsync(row => row.Id == change.TaskId, cancellationToken) is not { } task)
            return;

        if (change.HeldAssignedToPersonId is { } assigneeId)
            await ProduceAssignedAsync(task, assigneeId, cancellationToken);

        if (change.HeldLandedInTeamId is { } teamId)
            await ProduceLandedAsync(task, teamId, cancellationToken);

        if (GivenTask.Of(task, change) is { } given)
            await ProduceGivenAsync(given, cancellationToken);
    }

    public async Task ProduceGivenAsync(GivenTask given, CancellationToken cancellationToken)
    {
        (TaskItem task, AssignmentPlacement to, long? fromPersonId, long? intakeTeamId) = given;
        Notice notice = new() { Kind = NoticeKind.TaskGivenAway, ActorId = MakerId(), TaskId = task.Id, GivenToId = to.AssigneeId, At = clock.GetUtcNow() };
        List<Delivery> deliveries = [];
        if (fromPersonId is { } formerId && formerId != to.AssigneeId)
            deliveries.Add(new Delivery(notice with { TeamId = to.AssigneeId is null ? to.TeamId : null }, [formerId]));

        if (intakeTeamId is not null && to.AssigneeId is not null && task.RequesterId is { } requesterId && requesterId != to.AssigneeId
            && !await db.TaskActivities.OfTaskBefore(task.Id, given.FirstEntryId).HaveGivenOutOfIntakeAsync(cancellationToken))
            deliveries.Add(new Delivery(notice with { Kind = NoticeKind.RequestAssigned, TeamId = intakeTeamId }, [requesterId]));

        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceDueAsync(TaskItem task, NoticeKind kind, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = kind, ActorId = null, IsReminder = true, ShouldWaitForReminderHour = true, TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [task.AssigneeId!.Value], ShouldIncludeActor: true)], cancellationToken);
    }

    public Task ProduceCompletedAsync(IReadOnlyCollection<CompletedTask> completed, CancellationToken cancellationToken) =>
        ProduceToOneEachAsync(completed.SelectMany(done => done.AskingIds.Cast<long?>().Append(done.Task.RequesterId).Distinct(), (done, personId) => new OnePersonNotice(done.Task, NoticeKind.TaskCompleted, personId) { MissingExpected = done.Missing }), cancellationToken);

    public Task ProduceToRequesterAsync(TaskItem task, NoticeKind kind, CancellationToken cancellationToken) =>
        ProduceToRequestersAsync([task], kind, cancellationToken);

    public Task ProduceToRequestersAsync(IReadOnlyCollection<TaskItem> tasks, NoticeKind kind, CancellationToken cancellationToken) =>
        ProduceToOneEachAsync(tasks.Select(task => new OnePersonNotice(task, kind, task.RequesterId)), cancellationToken);

    public async Task ProduceQuestionAsync(TaskItem task, Comment question, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.QuestionAsked, ActorId = question.AuthorId, TaskId = task.Id, At = question.CreatedAt, Comment = question };
        await DeliverAsync([new Delivery(notice, [task.RequesterId!.Value])], cancellationToken);
    }

    public async Task ProduceAnswerAsync(TaskItem task, Comment answer, CancellationToken cancellationToken)
    {
        long[] leaders = task.QuestionAskedByTeamId is { } teamId ? await TeamLeadersOrAncestorLeadsAsync(teamId, exceptPersonId: null, cancellationToken) : [];
        long[] told = task.QuestionAskedById is { } askerId ? [askerId] : leaders;
        Notice notice = new() { Kind = NoticeKind.QuestionAnswered, ActorId = answer.AuthorId, TaskId = task.Id, At = answer.CreatedAt, Comment = answer };
        await DeliverAsync([new Delivery(notice, told)], cancellationToken);
    }

    public async Task ProduceDueDateChangeAsync(TaskItem task, DueDateNotice change, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        long? actorId = MakerId();
        List<Delivery> deliveries = [];
        if (change.ShouldTellRequester && task.RequesterId is { } requesterId)
            deliveries.Add(new Delivery(new Notice { Kind = NoticeKind.DueDateChanged, ActorId = actorId, TaskId = task.Id, At = now, DueDateMove = change.Due }, [requesterId]));

        if (change.DidPassRequested)
        {
            long[] leads = (await TeamLeadsForAsync(task.AssigningTeamId, cancellationToken))
                .Where(personId => !change.ShouldTellRequester || personId != task.RequesterId)
                .ToArray();
            if (leads.Length > 0)
                deliveries.Add(new Delivery(new Notice { Kind = NoticeKind.DueDatePassedRequested, ActorId = actorId, TaskId = task.Id, At = now, DueDateMove = change.Due }, leads));
        }

        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceDueDateChangeUndoneAsync(TaskItem task, DueDateNotice change, CancellationToken cancellationToken)
    {
        List<long> told = [];
        if (change.ShouldTellRequester && task.RequesterId is { } requesterId)
            told.Add(requesterId);

        if (change.DidPassRequested)
            told.AddRange(await TeamLeadsForAsync(task.AssigningTeamId, cancellationToken));

        Notice notice = new() { Kind = NoticeKind.DueDateChangeUndone, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow(), DueDateMove = change.Due.Undo() };
        await DeliverAsync([new Delivery(notice, told.Distinct().ToArray())], cancellationToken);
    }

    public async Task ProduceDueDateExtendedAsync(TaskItem task, DateMove due, CancellationToken cancellationToken)
    {
        long[] leads = await TeamLeadsForAsync(task.AssigningTeamId, cancellationToken);
        long[] recipients = task.RequesterId is { } requesterId ? leads.Append(requesterId).Distinct().ToArray() : leads;
        Notice notice = new() { Kind = NoticeKind.DueDateExtendedPastRequested, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow(), DueDateMove = due };
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceTriageTargetPassedAsync(TaskItem task, long teamId, CancellationToken cancellationToken)
    {
        long[] recipients = await TeamLeadersOrAncestorLeadsAsync(teamId, exceptPersonId: null, cancellationToken);
        if (recipients.Length == 0)
            return;

        Notice notice = new() { Kind = NoticeKind.TriageTargetPassed, ActorId = null, ShouldWaitForReminderHour = true, TaskId = task.Id, At = clock.GetUtcNow(), TeamId = teamId };
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceStatusUpdateDueAsync(Project project, CancellationToken cancellationToken)
    {
        long[] recipients = project.OwnerId is { } ownerId ? [ownerId] : await TeamLeadersOrAncestorLeadsAsync(project.TeamId, exceptPersonId: null, cancellationToken);
        await ProduceAboutProjectAsync(new ProjectNotice(project, NoticeKind.StatusUpdateDue, recipients), cancellationToken);
    }

    public async Task ProduceStatusLateAsync(Project project, CancellationToken cancellationToken)
    {
        long[] leaders = await TeamLeadersOrAncestorLeadsAsync(project.TeamId, exceptPersonId: null, cancellationToken);
        long[] owing = leaders.Where(leaderId => project.OwnerId is null || project.OwnerId == leaderId).ToArray();
        await ProduceAboutProjectAsync(new ProjectNotice(project, NoticeKind.OwedStatusLate, owing), cancellationToken);
        await ProduceAboutProjectAsync(new ProjectNotice(project, NoticeKind.StatusLate, leaders.Except(owing).ToArray()), cancellationToken);
    }

    public async Task ProducePastTargetFinishAsync(Project project, long? changedById, CancellationToken cancellationToken)
    {
        long[] leads = await TeamLeadsForAsync(project.TeamId, cancellationToken);
        long[] recipients = project.OwnerId is { } ownerId ? leads.Prepend(ownerId).Distinct().ToArray() : leads;
        if (changedById is not { } actorId)
        {
            await ProduceAboutProjectAsync(new ProjectNotice(project, NoticeKind.PastTargetFinish, recipients), cancellationToken);
            return;
        }

        Notice notice = new() { Kind = NoticeKind.PastTargetFinish, ActorId = actorId, ProjectId = project.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, recipients)], cancellationToken);
    }

    public async Task ProduceMilestoneLateAsync(TaskItem milestone, Maker maker, CancellationToken cancellationToken)
    {
        Project project = milestone.Project;
        long[] recipients = project.OwnerId is { } ownerId ? [ownerId] : await TeamLeadersOrAncestorLeadsAsync(project.TeamId, exceptPersonId: null, cancellationToken);
        if (recipients.Length == 0)
            return;

        Notice notice = new() { Kind = NoticeKind.MilestoneLate, ActorId = maker.PersonId, ShouldWaitForReminderHour = maker == Maker.HASANA, TaskId = milestone.Id, ProjectId = project.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: maker.PersonId is null) { MakerKind = maker.Kind }], cancellationToken);
    }

    public async Task ProduceReviewRequestedAsync(TaskItem task, IReadOnlyList<ReviewAsk> asks, CancellationToken cancellationToken)
    {
        if (asks.All(ask => ask.ReviewerIds.Count == 0))
            return;

        Notice notice = new() { Kind = NoticeKind.ReviewRequested, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync(JoinRounds(asks.Select(ask => new Delivery(notice with { ReviewRounds = [ask.Round] }, ask.ReviewerIds.ToArray()))), cancellationToken);
    }

    public async Task ProduceReviewFilesChangedAsync(TaskItem task, ReviewAsk ask, CancellationToken cancellationToken)
    {
        if (ask.ReviewerIds.Count == 0)
            return;

        Notice notice = new() { Kind = NoticeKind.ReviewFilesChanged, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow(), ReviewRounds = [ask.Round] };
        await DeliverAsync([new Delivery(notice, ask.ReviewerIds.ToArray())], cancellationToken);
    }

    public async Task ProduceVerdictAsync(TaskItem task, VerdictGiven given, CancellationToken cancellationToken)
    {
        ReviewVerdict verdict = given.Verdict;
        NoticeKind kind = verdict.Kind switch
        {
            Verdict.Approve => NoticeKind.ReviewApproved,
            Verdict.RequestChanges => NoticeKind.ReviewChangesRequested,
            Verdict.Reject => NoticeKind.ReviewRejected,
            Verdict.Comment => NoticeKind.ReviewCommented,
            _ => throw new ArgumentOutOfRangeException(nameof(given)),
        };
        Notice notice = new() { Kind = kind, ActorId = verdict.ReviewerId, TaskId = task.Id, At = verdict.At, Verdict = verdict };
        long[] told = Unmentioned([task.AssigneeId ?? verdict.Round.AuthorId], given.Mentioned);
        List<Delivery> mentions = await MentionDeliveriesAsync(new Mentioning(notice with { Kind = NoticeKind.MentionedYou }, given.Mentioned, told), cancellationToken);
        long[] rejectedFor = given.RejectedForId is { } requesterId ? [requesterId] : [];
        IEnumerable<long> toldBefore = given.ToldBeforeIds.Except(mentions.SelectMany(delivery => delivery.PersonIds)).Except(rejectedFor);
        await DeliverAsync([new Delivery(notice, [.. toldBefore.Union(told)]), .. mentions, new Delivery(notice with { Kind = NoticeKind.WorkRejected }, rejectedFor)], cancellationToken);
    }

    public async Task ProducePullRequestAsync(TaskItem task, PullRequestNotice pull, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = pull.Kind, ActorId = null, TaskId = task.Id, At = clock.GetUtcNow() };
        long told = task.AssigneeId ?? pull.AuthorId;
        long[] recipients = pull.RequesterId is { } requesterId ? [.. new[] { told, requesterId }.Distinct()] : [told];
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceDecisionRequestedAsync(TaskItem task, DecisionAsk ask, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.DecisionRequested, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow(), DecisionRounds = [ask.Round] };
        await DeliverAsync([new Delivery(notice, [ask.DeciderId])], cancellationToken);
    }

    public Task ProduceTeamReviewRequestedAsync(TaskItem task, TeamReviewAsk ask, CancellationToken cancellationToken) =>
        ProduceTeamRoutingNoticeAsync(task, new TeamRoutingNotice(ask.TeamId, NoticeKind.TeamReviewRequested, ReviewRounds: ask.Rounds), cancellationToken);

    public Task ProduceTeamDecisionRequestedAsync(TaskItem task, TeamDecisionAsk ask, CancellationToken cancellationToken) =>
        ProduceTeamRoutingNoticeAsync(task, new TeamRoutingNotice(ask.TeamId, NoticeKind.TeamDecisionRequested, DecisionRounds: [ask.Round]), cancellationToken);

    public async Task ProduceReviewHandedAsync(TaskItem task, ReviewHandOffNotice handOff, CancellationToken cancellationToken)
    {
        long actorId = actor.RequirePersonId();
        DateTimeOffset now = clock.GetUtcNow();
        await DeliverAsync(
        [
            new Delivery(new Notice { Kind = NoticeKind.ReviewRequested, ActorId = actorId, TaskId = task.Id, At = now, ReviewRounds = [handOff.Round] }, [handOff.NewReviewerId]),
            new Delivery(new Notice { Kind = NoticeKind.ReviewHanded, ActorId = actorId, TaskId = task.Id, At = now }, [handOff.Round.AuthorId]),
        ], cancellationToken);
    }

    public async Task ProduceRemindersAsync(TaskItem task, IReadOnlyList<Reminder> reminders, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<Delivery> deliveries = new();
        foreach (Reminder reminder in reminders)
        {
            Notice notice = new()
            {
                Kind = reminder.Kind,
                ActorId = null,
                TaskId = task.Id,
                At = now,
                IsReminder = true,
                ShouldWaitForReminderHour = true,
                TeamId = reminder.TeamId,
                ReviewRounds = reminder.ReviewRound is { } reviewRound ? [reviewRound] : [],
                DecisionRounds = reminder.DecisionRound is { } decisionRound ? [decisionRound] : [],
            };
            long[] recipients = reminder.TeamId is { } teamId
                ? await TeamLeadersOrAncestorLeadsAsync(teamId, exceptPersonId: null, cancellationToken)
                : [reminder.PersonId!.Value];
            deliveries.Add(new Delivery(notice, recipients, ShouldIncludeActor: true));
        }

        await DeliverAsync(JoinRounds(deliveries), cancellationToken);
    }

    public async Task ProduceReviewDeclinedAsync(TaskItem task, ReviewRound round, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.ReviewDeclined, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow(), ReviewRounds = [round] };
        await DeliverAsync([new Delivery(notice, [round.AuthorId])], cancellationToken);
    }

    public async Task ProduceStalledAsync(TaskItem task, IReadOnlyList<Stall> stalls, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<Delivery> deliveries = stalls
            .DistinctBy(stall => stall.MoverId)
            .GroupBy(stall => stall.By, stall => stall.MoverId)
            .Select(told => new Delivery(new Notice { Kind = told.Key.IsAssignee ? NoticeKind.ReviewerBecameAssignee : NoticeKind.AskedPersonDeactivated, ActorId = told.Key.PersonId, TaskId = task.Id, At = now }, told.ToArray()))
            .ToList();
        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceDecisionAsync(TaskItem task, DecisionRound round, CancellationToken cancellationToken)
    {
        NoticeKind kind = round.Outcome switch
        {
            DecisionOutcome.OptionPicked or DecisionOutcome.Answered => NoticeKind.DecisionMade,
            DecisionOutcome.RevisionAsked => NoticeKind.DecisionRevisionAsked,
            DecisionOutcome.Declined => NoticeKind.ProposalDeclined,
            _ => throw new ArgumentOutOfRangeException(nameof(round)),
        };
        Notice notice = new() { Kind = kind, ActorId = round.DeciderId!.Value, TaskId = task.Id, At = round.DecidedAt!.Value, DecisionRounds = [round] };
        long[] told = task.AssigneeId is { } assigneeId ? [round.AuthorId, assigneeId] : [round.AuthorId];
        await DeliverAsync([new Delivery(notice, told)], cancellationToken);
    }

    public async Task ProduceDecisionMentionsAsync(TaskItem task, DecisionMentions mentions, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedYou, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow(), DecisionRounds = [mentions.Round], IsMentionedInAnswer = mentions.IsInAnswer };
        await DeliverAsync(await MentionDeliveriesAsync(new Mentioning(notice, mentions.Mentioned, mentions.AlreadyTold), cancellationToken), cancellationToken);
    }

    public async Task ProduceCommentAsync(Comment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        if (comment.AuthorKind == ActorKind.Rule)
        {
            await ProduceMentionsAsync(comment, mentioned, cancellationToken);
            return;
        }

        Notice notice = MentionIn(comment);
        List<Delivery> deliveries = await MentionDeliveriesAsync(new Mentioning(notice, mentioned, []), cancellationToken);
        List<long> concerned = await db.TaskFollowers.Where(follower => follower.TaskId == comment.TaskId).Select(follower => follower.PersonId)
            .Union(db.Tasks.Where(task => task.Id == comment.TaskId && task.AssigneeId != null).Select(task => task.AssigneeId!.Value))
            .Union(db.Tasks.Where(task => task.Id == comment.TaskId && task.RequesterId != null).Select(task => task.RequesterId!.Value))
            .ToListAsync(cancellationToken);
        deliveries.Add(new Delivery(notice with { Kind = NoticeKind.TaskCommented }, concerned.Except(deliveries.SelectMany(delivery => delivery.PersonIds)).ToArray()));
        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task RetellCommentAsync(Comment comment, CancellationToken cancellationToken)
    {
        List<InboxItem> items = await db.InboxItems
            .Where(item => item.TaskId == comment.TaskId && item.Kind == NoticeKind.TaskCommented && (item.CommentId == comment.Id || item.OtherCommentIds.Contains(comment.Id)))
            .OrderBy(item => item.Id).ToListAsync(cancellationToken);
        long[] joinedIds = items.SelectMany(item => item.ToldCommentIds()).Distinct().ToArray();
        List<Comment> standing = await db.Comments.Where(joined => joinedIds.Contains(joined.Id) && joined.Id != comment.Id && joined.DeletedAt == null).ToListAsync(cancellationToken);
        if (!comment.IsDeleted)
            standing.Add(comment);

        List<long> turnedBackIds = [];
        foreach (InboxItem item in items)
        {
            if (standing.Where(joined => item.ToldCommentIds().Contains(joined.Id)).OrderBy(joined => joined.CreatedAt).ThenBy(joined => joined.Id).LastOrDefault() is not { } newest)
                continue;

            if (item.CommentId == comment.Id && newest != comment)
                turnedBackIds.Add(item.Id);

            item.TellOf(newest);
        }

        await db.NoticeDeliveries.Where(delivery => turnedBackIds.Contains(delivery.InboxItemId!.Value) && delivery.QueuedAt >= comment.CreatedAt).ExecuteDeleteAsync(cancellationToken);
    }

    public Task ProduceMentionsAsync(Comment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken) =>
        TellMentionedAsync(MentionIn(comment), mentioned, cancellationToken);

    public async Task ProduceDescriptionMentionsAsync(TaskItem task, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedYou, ActorId = MakerId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await TellMentionedAsync(notice, mentioned, cancellationToken);
    }

    public async Task ProduceNewTaskMentionsAsync(IReadOnlyCollection<MentioningTask> tasks, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedYou, ActorId = actor.RequirePersonId(), At = clock.GetUtcNow() };
        long[] teamIds = tasks.SelectMany(task => task.Mentions).IdsOf(MentionKind.Team);
        ILookup<long, long> leaders = await ReadAddressedAsync(teamIds, cancellationToken);
        List<Delivery> deliveries = tasks.Select(task => new Mentioning(notice with { TaskId = task.TaskId }, task.Mentions, []))
            .SelectMany(mentioning => MentionDeliveries(mentioning, leaders)).ToList();
        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceProjectDescriptionMentionsAsync(Project project, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedInProject, ActorId = actor.RequirePersonId(), ProjectId = project.Id, At = clock.GetUtcNow() };
        await TellMentionedAsync(notice, mentioned, cancellationToken);
    }

    public async Task ProduceMadeFromTemplateAsync(MadeFromTemplate made, CancellationToken cancellationToken)
    {
        Project project = made.Project;
        Notice notice = new() { Kind = NoticeKind.NamedProjectOwner, ActorId = actor.RequirePersonId(), ProjectId = project.Id, At = clock.GetUtcNow() };
        long[] owner = project.OwnerId is { } ownerId ? [ownerId] : [];
        long[] members = made.MemberIds.Except(owner).ToArray();
        Mentioning mentioning = new(notice with { Kind = NoticeKind.MentionedInProject }, project.Description.Mentions(cancellationToken), [.. owner, .. members]);
        List<Delivery> mentioned = await MentionDeliveriesAsync(mentioning, cancellationToken);
        List<Delivery> deliveries = [new Delivery(notice, owner), new Delivery(notice with { Kind = NoticeKind.AddedToProject }, members), .. mentioned];
        if (made.IsPastTargetFinish)
        {
            long[] leads = await TeamLeadsForAsync(project.TeamId, cancellationToken);
            deliveries.Add(new Delivery(notice with { Kind = NoticeKind.PastTargetFinish }, leads.Except(deliveries.SelectMany(delivery => delivery.PersonIds)).ToArray()));
        }

        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceGoalDescriptionMentionsAsync(Goal goal, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedInGoal, ActorId = actor.RequirePersonId(), GoalId = goal.Id, At = clock.GetUtcNow() };
        await TellMentionedAsync(notice, mentioned, cancellationToken);
    }

    public Task ProduceDescriptionReplacedAsync(ReplacedDescriptionNotice told, CancellationToken cancellationToken) =>
        DeliverAsync([new Delivery(told.Notice, told.PersonIds)], cancellationToken);

    public async Task ProduceStatusUpdateMentionsAsync(StatusUpdate update, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedInStatusUpdate, ActorId = actor.RequirePersonId(), ProjectId = update.ProjectId, At = clock.GetUtcNow() };
        await TellMentionedAsync(notice, mentioned, cancellationToken);
    }

    public async Task ProduceRecordedDecisionMentionsAsync(RecordedDecision decision, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedInRecordedDecision, ActorId = actor.RequirePersonId(), ProjectId = decision.ProjectId, At = clock.GetUtcNow() };
        await TellMentionedAsync(notice, mentioned, cancellationToken);
    }

    public async Task ProduceSupersedingAsync(SupersedingNotice notice, CancellationToken cancellationToken)
    {
        Notice told = new() { Kind = notice.Kind, ActorId = actor.RequirePersonId(), At = clock.GetUtcNow() };
        List<Delivery> deliveries = notice.Requests.Select(request =>
        {
            DecisionRound decided = request.CurrentRound;
            long?[] concerned = [decided.DeciderId, decided.AuthorId, request.Task.AssigneeId];
            return new Delivery(told with { TaskId = request.TaskId, DecisionRounds = [decided] }, concerned.OfType<long>().Distinct().ToArray());
        }).ToList();
        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceStatusUpdateCommentAsync(StatusUpdateComment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        long[] author = comment.StatusUpdate.AuthorId is { } authorId ? Unmentioned([authorId], mentioned) : [];
        Notice commented = new() { Kind = NoticeKind.CommentedOnStatusUpdate, ActorId = comment.AuthorId, ProjectId = comment.StatusUpdate.ProjectId, At = comment.CreatedAt, StatusUpdateComment = comment };
        List<Delivery> mentions = await MentionDeliveriesAsync(new Mentioning(commented with { Kind = NoticeKind.MentionedInStatusUpdateComment }, mentioned, author), cancellationToken);
        await DeliverAsync([new Delivery(commented, author), .. mentions], cancellationToken);
    }

    public async Task ProduceStatusUpdateCommentMentionsAsync(StatusUpdateComment comment, IReadOnlyList<MentionLink> mentioned, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedInStatusUpdateComment, ActorId = comment.AuthorId, ProjectId = comment.StatusUpdate.ProjectId, At = comment.EditedAt ?? comment.CreatedAt, StatusUpdateComment = comment };
        await TellMentionedAsync(notice, mentioned, cancellationToken);
    }

    public async Task ProduceWizardRoundAskedAsync(WizardRoundNotice round, CancellationToken cancellationToken)
    {
        long? untoldId = round.ShouldTellMaker ? null : MakerOf(round).PersonId;
        db.InboxItems.RemoveRange(await db.InboxItems
            .Where(item => item.WizardRoundId == round.RoundId && item.Kind == NoticeKind.WizardRoundAsked && item.RecipientId != untoldId && round.PersonIds.Contains(item.RecipientId))
            .ToListAsync(cancellationToken));
        await ProduceAboutWizardRoundAsync(NoticeKind.WizardRoundAsked, round, cancellationToken);
    }

    public Task ProduceWizardRoundFinishedAsync(WizardRoundNotice round, CancellationToken cancellationToken) =>
        ProduceAboutWizardRoundAsync(NoticeKind.WizardRoundFinished, round, cancellationToken);

    private Task ProduceAboutWizardRoundAsync(NoticeKind kind, WizardRoundNotice round, CancellationToken cancellationToken)
    {
        Maker maker = MakerOf(round);
        Notice notice = new() { Kind = kind, ActorId = maker.PersonId, TaskId = round.TaskId, WizardRoundId = round.RoundId, At = clock.GetUtcNow() };
        return DeliverAsync([new Delivery(notice, round.PersonIds, round.ShouldTellMaker) { MakerKind = maker.Kind }], cancellationToken);
    }

    private Maker MakerOf(WizardRoundNotice round) => round.Maker ?? actor.RequireMaker();

    /// <summary>The notice that <paramref name="comment" /> on a task mentions its recipient.</summary>
    private static Notice MentionIn(Comment comment) =>
        new() { Kind = NoticeKind.MentionedYou, ActorId = comment.AuthorId, TaskId = comment.TaskId, At = comment.EditedAt ?? comment.CreatedAt, Comment = comment };

    /// <summary>Those of <paramref name="personIds" /> whom <paramref name="mentions" /> do not name.</summary>
    private static long[] Unmentioned(long[] personIds, IReadOnlyList<MentionLink> mentions) => personIds.Except(mentions.IdsOf(MentionKind.Person)).ToArray();

    private async Task TellMentionedAsync(Notice notice, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken) =>
        await DeliverAsync(await MentionDeliveriesAsync(new Mentioning(notice, mentions, []), cancellationToken), cancellationToken);

    /// <summary>The deliveries of the notice to the people the mentions name and the leads and Dispatchers of the teams they name, apart from those already told.</summary>
    private async Task<List<Delivery>> MentionDeliveriesAsync(Mentioning mentioning, CancellationToken cancellationToken) =>
        MentionDeliveries(mentioning, await ReadAddressedAsync(mentioning.Mentions.IdsOf(MentionKind.Team), cancellationToken));

    /// <summary>As <see cref="MentionDeliveriesAsync" />, with the <paramref name="leaders" /> of the teams read.</summary>
    private static List<Delivery> MentionDeliveries(Mentioning mentioning, ILookup<long, long> leaders)
    {
        (Notice notice, IReadOnlyList<MentionLink> mentions, long[] alreadyTold) = mentioning;
        HashSet<long> told = alreadyTold.ToHashSet();
        long[] people = mentions.IdsOf(MentionKind.Person).Where(told.Add).ToArray();
        List<Delivery> deliveries = [new Delivery(notice, people)];
        foreach (long teamId in mentions.IdsOf(MentionKind.Team))
            deliveries.Add(new Delivery(notice with { Kind = TeamKindOf(notice.Kind), TeamId = teamId }, leaders[teamId].Where(told.Add).ToArray()));

        return deliveries;
    }

    private static NoticeKind TeamKindOf(NoticeKind kind) => kind switch
    {
        NoticeKind.MentionedInProject => NoticeKind.MentionedYourTeamInProject,
        NoticeKind.MentionedInStatusUpdate => NoticeKind.MentionedYourTeamInStatusUpdate,
        NoticeKind.MentionedInStatusUpdateComment => NoticeKind.MentionedYourTeamInStatusUpdateComment,
        NoticeKind.MentionedInRecordedDecision => NoticeKind.MentionedYourTeamInRecordedDecision,
        NoticeKind.MentionedInGoal => NoticeKind.MentionedYourTeamInGoal,
        NoticeKind.MentionedInGoalStatusUpdate => NoticeKind.MentionedYourTeamInGoalStatusUpdate,
        _ => NoticeKind.MentionedYourTeam,
    };

    /// <summary>The ids of the leads and Dispatchers of the teams with <paramref name="teamIds" /> themselves, by team id.</summary>
    private async Task<ILookup<long, long>> ReadAddressedAsync(long[] teamIds, CancellationToken cancellationToken) =>
        (await db.TeamMemberships.AsNoTracking()
            .Where(membership => teamIds.Contains(membership.TeamId) && TeamRoutingExtensions.ADDRESSED_ROLES.Contains(membership.Role))
            .Select(membership => new { membership.TeamId, membership.PersonId })
            .ToListAsync(cancellationToken)).ToLookup(row => row.TeamId, row => row.PersonId);

    /// <summary>The people asked to act for <paramref name="teamId" />, apart from <paramref name="exceptPersonId" />.</summary>
    private async Task<long[]> TeamLeadersOrAncestorLeadsAsync(long teamId, long? exceptPersonId, CancellationToken cancellationToken) =>
        (await db.ReadRoutersAsync([teamId], exceptPersonId, cancellationToken))[teamId];

    /// <summary>The leads of <paramref name="teamId" />, or of the nearest team above it that has one.</summary>
    private async Task<long[]> TeamLeadsForAsync(long teamId, CancellationToken cancellationToken) =>
        (await db.ReadNearestLeadsAsync([teamId], cancellationToken))[teamId];

    /// <summary>Who is told of what lands in the Intake of each of <paramref name="teamIds" />.</summary>
    private Task<Dictionary<long, long[]>> ReadArrivalRecipientsAsync(long[] teamIds, CancellationToken cancellationToken) =>
        reads.OnceAsync((nameof(NoticeKind.LandedInIntake), string.Join(',', teamIds)), () => db.ReadArrivalRecipientsAsync(teamIds, cancellationToken));

    private async Task ProduceToAdminsAsync(Notice notice, CancellationToken cancellationToken)
    {
        long[] admins = await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).Select(person => person.Id).ToArrayAsync(cancellationToken);
        await DeliverAsync([new Delivery(notice, admins, ShouldIncludeActor: true)], cancellationToken);
    }

    /// <summary>Delivers <paramref name="notice" /> to the person with <paramref name="personId" /> alone, unless they made it.</summary>
    private Task ProduceForAsync(Notice notice, long personId, CancellationToken cancellationToken) =>
        DeliverAsync([new Delivery(notice, [personId])], cancellationToken);

    private Task ProduceToGoalOwnerAsync(Goal goal, Notice notice, CancellationToken cancellationToken) =>
        goal.OwnerId is { } ownerId ? ProduceForAsync(notice, ownerId, cancellationToken) : Task.CompletedTask;

    /// <summary>Delivers a notice about a project that Hasana makes as a day starts.</summary>
    private async Task ProduceAboutProjectAsync(ProjectNotice told, CancellationToken cancellationToken)
    {
        if (told.PersonIds.Length == 0)
            return;

        Notice notice = new() { Kind = told.Kind, ActorId = null, ShouldWaitForReminderHour = true, ProjectId = told.Project.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, told.PersonIds, ShouldIncludeActor: true)], cancellationToken);
    }

    private async Task DeliverAsync(IReadOnlyList<Delivery> deliveries, CancellationToken cancellationToken)
    {
        long[] wanted = deliveries.SelectMany(delivery => delivery.PersonIds.Where(personId => delivery.ShouldIncludeActor || personId != delivery.Notice.ActorId)).Distinct().ToArray();
        if (wanted.Length == 0)
            return;

        List<Person> active = await db.People.AsNoTracking().Where(person => wanted.Contains(person.Id) && person.DeactivatedAt == null).ToListAsync(cancellationToken);
        long[] taskIds = deliveries.Select(delivery => delivery.Notice.TaskId).OfType<long>().Distinct().ToArray();
        Dictionary<long, TaskItem> tasks = await db.Tasks.IgnoreQueryFilters().Where(task => taskIds.Contains(task.Id)).ToDictionaryAsync(task => task.Id, cancellationToken);

        foreach (Delivery delivery in deliveries)
        {
            ActorKind kind = KindOf(delivery);
            TaskItem? task = delivery.Notice.TaskId is { } about ? tasks.GetValueOrDefault(about) : null;
            List<Person> recipients = active.Where(person => (delivery.ShouldIncludeActor || person.Id != delivery.Notice.ActorId) && delivery.PersonIds.Contains(person.Id)).ToList();
            if (recipients.Count == 0)
                continue;

            gathered.Add(delivery.Notice with
            {
                ActorKind = kind,
                RuleId = kind == ActorKind.Rule ? actor.Rule?.RuleId : delivery.Notice.RuleId,
                RequesterId = task?.RequesterId,
                AssigneeId = task?.AssigneeId,
                ShouldWaitForReminderHour = delivery.Notice.ShouldWaitForReminderHour || actor.Rule is { IsStartedByDay: true },
            }, recipients);
        }
    }

    /// <summary>The id of the person whose change is told; null when an Actor that is no person made it.</summary>
    private long? MakerId() => actor.RequireMaker().PersonId;

    /// <summary>What sort of Actor the notice comes from: the one the delivery says, or Hasana when it names no person while a person acts.</summary>
    private ActorKind KindOf(Delivery delivery)
    {
        if (delivery.MakerKind is { } made)
            return made;

        if (delivery.Notice.ActorId is not { } actorId)
            return actor.Kind.HasPerson() ? ActorKind.Hasana : actor.Kind;

        return Maker.Of(actorId, !delivery.ShouldIncludeActor && actor.IsAgent && actorId == actor.PersonId).Kind;
    }

    private Task ProduceToOneAsync(OnePersonNotice told, CancellationToken cancellationToken) => ProduceToOneEachAsync([told], cancellationToken);

    /// <summary>Tells the person of each of <paramref name="notices" /> that has one, in the same queries however many there are.</summary>
    private async Task ProduceToOneEachAsync(IEnumerable<OnePersonNotice> notices, CancellationToken cancellationToken)
    {
        List<Delivery> deliveries = [];
        foreach (OnePersonNotice told in notices)
        {
            if (told.PersonId is { } personId)
                deliveries.Add(new Delivery(new Notice { Kind = told.Kind, ActorId = told.By is { } maker ? maker.PersonId : MakerId(), TaskId = told.Task.Id, FileName = told.FileName, Expected = told.Expected, MissingExpected = told.MissingExpected ?? [], At = clock.GetUtcNow() }, [personId]) { MakerKind = told.By?.Kind });
        }

        await DeliverAsync(deliveries, cancellationToken);
    }

    private async Task ProduceTeamRoutingNoticeAsync(TaskItem task, TeamRoutingNotice routing, CancellationToken cancellationToken)
    {
        long[] recipients = await TeamLeadersOrAncestorLeadsAsync(routing.TeamId, exceptPersonId: null, cancellationToken);
        if (recipients.Length == 0)
            return;

        Notice notice = new()
        {
            Kind = routing.Kind,
            ActorId = MakerId(),
            TaskId = task.Id,
            At = clock.GetUtcNow(),
            TeamId = routing.TeamId,
            ReviewRounds = routing.ReviewRounds ?? [],
            DecisionRounds = routing.DecisionRounds ?? [],
        };
        await DeliverAsync([new Delivery(notice, recipients)], cancellationToken);
    }

    /// <summary>The <paramref name="deliveries" /> joined so that each person gets one notice of a kind, about every round theirs are about, and people told of the same rounds share one.</summary>
    private static List<Delivery> JoinRounds(IEnumerable<Delivery> deliveries)
    {
        List<(List<Delivery> Parts, List<long> PersonIds)> groups = new();
        foreach (IGrouping<(NoticeKind Kind, long PersonId), Delivery> told in deliveries.SelectMany(delivery => delivery.PersonIds, (delivery, personId) => (Delivery: delivery, PersonId: personId))
                     .GroupBy(entry => (entry.Delivery.Notice.Kind, entry.PersonId), entry => entry.Delivery))
        {
            List<Delivery> parts = told.Distinct().ToList();
            int alike = groups.FindIndex(group => group.Parts.SequenceEqual(parts));
            if (alike < 0)
                groups.Add((parts, [told.Key.PersonId]));
            else
                groups[alike].PersonIds.Add(told.Key.PersonId);
        }

        return groups.Select(group => group.Parts[0] with
        {
            Notice = group.Parts[0].Notice with
            {
                ReviewRounds = group.Parts.SelectMany(part => part.Notice.ReviewRounds).Distinct().ToList(),
                DecisionRounds = group.Parts.SelectMany(part => part.Notice.DecisionRounds).Distinct().ToList(),
            },
            PersonIds = group.PersonIds.ToArray(),
        }).ToList();
    }

    private sealed record Delivery(Notice Notice, long[] PersonIds, bool ShouldIncludeActor = false)
    {
        /// <summary>What sort of Actor the notice comes from; null for the current one.</summary>
        public ActorKind? MakerKind { get; init; }
    }

    /// <summary>What a notice tells of mentioning, and the ids of the people told of it otherwise.</summary>
    private readonly record struct Mentioning(Notice Notice, IReadOnlyList<MentionLink> Mentions, long[] AlreadyTold);

    private readonly record struct OnePersonNotice(TaskItem Task, NoticeKind Kind, long? PersonId)
    {
        /// <summary>What the Expected deliverable it tells of goes by; null for none.</summary>
        public ExpectedDeliverableName? Expected { get; init; }

        /// <summary>The name of the file found to hold malware; null for none.</summary>
        public string? FileName { get; init; }

        /// <summary>What the missing Expected deliverables of a completed task, or those missing again without an infected file, go by; null for none.</summary>
        public IReadOnlyList<ExpectedDeliverableName>? MissingExpected { get; init; }

        /// <summary>Who did what it tells of; null for whoever makes the change.</summary>
        public Maker? By { get; init; }
    }

    private readonly record struct ProjectNotice(Project Project, NoticeKind Kind, long[] PersonIds);

    private readonly record struct TeamRoutingNotice(long TeamId, NoticeKind Kind, IReadOnlyList<ReviewRound>? ReviewRounds = null, IReadOnlyList<DecisionRound>? DecisionRounds = null);
}
