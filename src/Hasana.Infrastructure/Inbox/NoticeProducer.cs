using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Application.Inbox;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class NoticeProducer(HasanaDbContext db, IEnumerable<INoticeChannel> channels, IChangeActor actor, TimeProvider clock) : INoticeProducer
{
    private static readonly TeamRole[] ADDRESSED_ROLES = [TeamRole.Lead, TeamRole.Dispatcher];

    public async Task ProduceAgentConnectedAsync(AgentConnection connection, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.AgentConnected, ActorId = connection.PersonId, AgentConnection = connection, At = connection.ConnectedAt };
        Person person = await db.People.AsNoTracking().SingleAsync(candidate => candidate.Id == connection.PersonId, cancellationToken);
        foreach (INoticeChannel channel in channels)
            await channel.DeliverAsync(notice, [person], cancellationToken);
    }

    public async Task ProduceFileInfectedAsync(Attachment file, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.FileInfected, ActorId = file.AddedById, TaskId = file.TaskId, FileName = file.Name, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [file.AddedById], ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceAssignedAsync(TaskItem task, long assigneeId, CancellationToken cancellationToken)
    {
        long actorId = actor.RequirePersonId();
        if (assigneeId == actorId)
            return;

        Notice notice = new() { Kind = NoticeKind.Assigned, ActorId = actorId, TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [assigneeId])], cancellationToken);
    }

    public async Task ProduceLandedAsync(TaskItem task, long teamId, CancellationToken cancellationToken)
    {
        long[] leaders = await db.TeamMemberships
            .Where(membership => membership.TeamId == teamId && ADDRESSED_ROLES.Contains(membership.Role))
            .Select(membership => membership.PersonId)
            .ToArrayAsync(cancellationToken);
        Notice notice = new() { Kind = NoticeKind.LandedInIntake, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow(), TeamId = teamId };
        await DeliverAsync([new Delivery(notice, leaders)], cancellationToken);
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

    public async Task ProduceToRequesterAsync(TaskItem task, NoticeKind kind, CancellationToken cancellationToken)
    {
        if (task.RequesterId is not { } requesterId)
            return;

        Notice notice = new() { Kind = kind, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [requesterId])], cancellationToken);
    }

    public async Task ProduceQuestionAsync(TaskItem task, Comment question, CancellationToken cancellationToken)
    {
        if (question.Mentions.Any(mention => mention.Kind == MentionKind.Person && mention.TargetId == task.RequesterId))
            return;

        Notice notice = new() { Kind = NoticeKind.QuestionAsked, ActorId = question.AuthorId, TaskId = task.Id, At = question.CreatedAt, Comment = question };
        await DeliverAsync([new Delivery(notice, [task.RequesterId!.Value])], cancellationToken);
    }

    public async Task ProduceAnswerAsync(TaskItem task, Comment answer, CancellationToken cancellationToken)
    {
        long[] teams = answer.Mentions.Where(mention => mention.Kind == MentionKind.Team).Select(mention => mention.TargetId).ToArray();
        List<long> mentioned = await db.TeamMemberships
            .Where(membership => teams.Contains(membership.TeamId) && ADDRESSED_ROLES.Contains(membership.Role))
            .Select(membership => membership.PersonId)
            .ToListAsync(cancellationToken);
        mentioned.AddRange(answer.Mentions.Where(mention => mention.Kind == MentionKind.Person).Select(mention => mention.TargetId));
        long[] told = new[] { task.AssigneeId, task.QuestionAskedById }.OfType<long>().Distinct().Except(mentioned).ToArray();
        Notice notice = new() { Kind = NoticeKind.QuestionAnswered, ActorId = answer.AuthorId, TaskId = task.Id, At = answer.CreatedAt, Comment = answer };
        await DeliverAsync([new Delivery(notice, told)], cancellationToken);
    }

    public async Task ProduceDueDateChangeAsync(TaskItem task, DueDateChange change, CancellationToken cancellationToken)
    {
        long actorId = actor.RequirePersonId();
        DateTimeOffset now = clock.GetUtcNow();
        List<Delivery> deliveries = [];
        if (change.ShouldTellRequester && task.RequesterId is { } requesterId)
            deliveries.Add(new Delivery(new Notice { Kind = NoticeKind.DueDateChanged, ActorId = actorId, TaskId = task.Id, At = now }, [requesterId]));

        if (change.DidPassRequested)
        {
            long[] leads = (await TeamLeadsForAsync(task.AssigningTeamId, cancellationToken))
                .Where(personId => !change.ShouldTellRequester || personId != task.RequesterId)
                .ToArray();
            if (leads.Length > 0)
                deliveries.Add(new Delivery(new Notice { Kind = NoticeKind.DueDatePassedRequested, ActorId = actorId, TaskId = task.Id, At = now }, leads));
        }

        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceDueDateExtendedAsync(TaskItem task, CancellationToken cancellationToken)
    {
        long[] leads = await TeamLeadsForAsync(task.AssigningTeamId, cancellationToken);
        long[] recipients = task.RequesterId is { } requesterId ? leads.Append(requesterId).Distinct().ToArray() : leads;
        Notice notice = new() { Kind = NoticeKind.DueDateExtendedPastRequested, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceTriageTargetPassedAsync(TaskItem task, long teamId, CancellationToken cancellationToken)
    {
        long[] recipients = await TeamLeadersOrAncestorLeadsAsync(teamId, exceptPersonId: null, cancellationToken);
        if (recipients.Length == 0)
            return;

        long actorId = task.RequesterId ?? recipients[0];
        Notice notice = new() { Kind = NoticeKind.TriageTargetPassed, ActorId = actorId, TaskId = task.Id, At = clock.GetUtcNow(), TeamId = teamId };
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceReviewRequestedAsync(TaskItem task, IReadOnlyList<long> reviewerIds, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.ReviewRequested, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, reviewerIds.ToArray())], cancellationToken);
    }

    public async Task ProduceVerdictAsync(TaskItem task, ReviewVerdict verdict, CancellationToken cancellationToken)
    {
        NoticeKind kind = verdict.Kind switch
        {
            Verdict.Approve => NoticeKind.ReviewApproved,
            Verdict.RequestChanges => NoticeKind.ReviewChangesRequested,
            Verdict.Reject => NoticeKind.ReviewRejected,
            Verdict.Comment => NoticeKind.ReviewCommented,
            _ => throw new ArgumentOutOfRangeException(nameof(verdict)),
        };
        Notice notice = new() { Kind = kind, ActorId = verdict.ReviewerId, TaskId = task.Id, At = verdict.At };
        await DeliverAsync([new Delivery(notice, [task.AssigneeId ?? verdict.Round.AuthorId])], cancellationToken);
    }

    public async Task ProducePullRequestAsync(TaskItem task, PullRequestNotice pull, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = pull.Kind, ActorId = pull.AuthorId, TaskId = task.Id, At = clock.GetUtcNow() };
        long told = task.AssigneeId ?? pull.AuthorId;
        long[] recipients = pull.RequesterId is { } requesterId ? [.. new[] { told, requesterId }.Distinct()] : [told];
        await DeliverAsync([new Delivery(notice, recipients, ShouldIncludeActor: true)], cancellationToken);
    }

    public async Task ProduceDecisionRequestedAsync(TaskItem task, long deciderId, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.DecisionRequested, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [deciderId])], cancellationToken);
    }

    public Task ProduceTeamReviewRequestedAsync(TaskItem task, long teamId, CancellationToken cancellationToken) =>
        ProduceTeamRoutingNoticeAsync(task, new TeamRoutingNotice(teamId, NoticeKind.TeamReviewRequested), cancellationToken);

    public Task ProduceTeamDecisionRequestedAsync(TaskItem task, long teamId, CancellationToken cancellationToken) =>
        ProduceTeamRoutingNoticeAsync(task, new TeamRoutingNotice(teamId, NoticeKind.TeamDecisionRequested), cancellationToken);

    public async Task ProduceReviewHandedAsync(TaskItem task, ReviewHandOffNotice handOff, CancellationToken cancellationToken)
    {
        long actorId = actor.RequirePersonId();
        DateTimeOffset now = clock.GetUtcNow();
        await DeliverAsync(
        [
            new Delivery(new Notice { Kind = NoticeKind.ReviewRequested, ActorId = actorId, TaskId = task.Id, At = now }, [handOff.NewReviewerId]),
            new Delivery(new Notice { Kind = NoticeKind.ReviewHanded, ActorId = actorId, TaskId = task.Id, At = now }, [handOff.AuthorId]),
        ], cancellationToken);
    }

    public async Task ProduceRemindersAsync(TaskItem task, IReadOnlyList<Reminder> reminders, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        HashSet<(NoticeKind Kind, long PersonId)> told = [];
        List<Delivery> deliveries = [];
        foreach (Reminder reminder in reminders)
        {
            long[] recipients = reminder.TeamId is { } teamId
                ? await TeamLeadersOrAncestorLeadsAsync(teamId, exceptPersonId: null, cancellationToken)
                : [reminder.PersonId!.Value];
            Notice notice = new() { Kind = reminder.Kind, ActorId = reminder.AuthorId, TaskId = task.Id, At = now, TeamId = reminder.TeamId };
            deliveries.Add(new Delivery(notice, recipients.Where(personId => told.Add((reminder.Kind, personId))).ToArray(), ShouldIncludeActor: true));
        }

        await DeliverAsync(deliveries, cancellationToken);
    }

    public async Task ProduceReviewDeclinedAsync(TaskItem task, long authorId, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.ReviewDeclined, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await DeliverAsync([new Delivery(notice, [authorId])], cancellationToken);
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
        Notice notice = new() { Kind = kind, ActorId = round.DeciderId!.Value, TaskId = task.Id, At = round.DecidedAt!.Value };
        long[] told = task.AssigneeId is { } assigneeId ? [round.AuthorId, assigneeId] : [round.AuthorId];
        await DeliverAsync([new Delivery(notice, told)], cancellationToken);
    }

    public async Task ProduceMentionsAsync(Comment comment, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedYou, ActorId = comment.AuthorId, TaskId = comment.TaskId, At = comment.CreatedAt, Comment = comment };
        await TellMentionedAsync(notice, comment.Mentions.Select(mention => new MentionLink(mention.Kind, mention.TargetId)).ToList(), cancellationToken);
    }

    public async Task ProduceDescriptionMentionsAsync(TaskItem task, string previous, CancellationToken cancellationToken)
    {
        Notice notice = new() { Kind = NoticeKind.MentionedYou, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow() };
        await TellMentionedAsync(notice, task.Description.Mentions().Except(previous.Mentions()).ToList(), cancellationToken);
    }

    private async Task TellMentionedAsync(Notice notice, IReadOnlyList<MentionLink> mentions, CancellationToken cancellationToken)
    {
        long[] people = mentions.Where(mention => mention.Kind == MentionKind.Person).Select(mention => mention.Id).ToArray();
        long[] teams = mentions.Where(mention => mention.Kind == MentionKind.Team).Select(mention => mention.Id).ToArray();
        List<Addressed> addressed = await db.TeamMemberships.AsNoTracking()
            .Where(membership => teams.Contains(membership.TeamId) && ADDRESSED_ROLES.Contains(membership.Role))
            .Select(membership => new Addressed(membership.TeamId, membership.PersonId))
            .ToListAsync(cancellationToken);
        HashSet<long> told = people.ToHashSet();
        List<Delivery> deliveries = [new Delivery(notice, people)];
        foreach (long teamId in teams)
        {
            long[] leaders = addressed.Where(row => row.TeamId == teamId).Select(row => row.PersonId).Where(told.Add).ToArray();
            deliveries.Add(new Delivery(notice with { Kind = NoticeKind.MentionedYourTeam, TeamId = teamId }, leaders));
        }

        await DeliverAsync(deliveries, cancellationToken);
    }

    /// <summary>The leads and Dispatchers of <paramref name="teamId" /> and, while none of them is a lead, the leads of the nearest team above that has one.</summary>
    private async Task<long[]> TeamLeadersOrAncestorLeadsAsync(long teamId, long? exceptPersonId, CancellationToken cancellationToken)
    {
        (long[] teams, List<TeamMembership> seats) = await ReadTeamLeadersAsync(teamId, exceptPersonId, cancellationToken);
        List<long> leaders = seats.Where(seat => seat.TeamId == teamId).Select(seat => seat.PersonId).ToList();
        if (!seats.Any(seat => seat.TeamId == teamId && seat.Role == TeamRole.Lead))
            leaders.AddRange(FirstAncestorLeads(teams, seats));

        return leaders.Distinct().ToArray();
    }

    /// <summary>The leads of <paramref name="teamId" />, or of the nearest team above it that has one.</summary>
    private async Task<long[]> TeamLeadsForAsync(long teamId, CancellationToken cancellationToken)
    {
        (long[] teams, List<TeamMembership> seats) = await ReadTeamLeadersAsync(teamId, exceptPersonId: null, cancellationToken);
        return FirstAncestorLeads(teams, seats);
    }

    private async Task<(long[] Teams, List<TeamMembership> Seats)> ReadTeamLeadersAsync(long teamId, long? exceptPersonId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] teams = tree.AncestorsOf(teamId).Prepend(teamId).ToArray();
        List<TeamMembership> seats = await db.TeamMemberships.AsNoTracking()
            .Where(membership => teams.Contains(membership.TeamId) && ADDRESSED_ROLES.Contains(membership.Role)
                                                                   && (exceptPersonId == null || membership.PersonId != exceptPersonId.Value)
                                                                   && membership.Person.DeactivatedAt == null)
            .ToListAsync(cancellationToken);
        return (teams, seats);
    }

    private static long[] FirstAncestorLeads(long[] teams, List<TeamMembership> seats)
    {
        foreach (long candidate in teams)
        {
            long[] leads = seats.Where(seat => seat.TeamId == candidate && seat.Role == TeamRole.Lead).Select(seat => seat.PersonId).ToArray();
            if (leads.Length > 0)
                return leads;
        }

        return [];
    }

    private async Task DeliverAsync(IReadOnlyList<Delivery> deliveries, CancellationToken cancellationToken)
    {
        long[] wanted = deliveries.SelectMany(delivery => delivery.PersonIds).Distinct().ToArray();
        if (wanted.Length == 0)
            return;

        List<Person> active = await db.People.AsNoTracking().Where(person => wanted.Contains(person.Id) && person.DeactivatedAt == null).ToListAsync(cancellationToken);
        foreach (Delivery delivery in deliveries)
        {
            TaskItem? task = delivery.Notice.TaskId is { } taskId ? await db.Tasks.FindAsync([taskId], cancellationToken) : null;
            List<Person> recipients = active.Where(person => (delivery.ShouldIncludeActor || person.Id != delivery.Notice.ActorId) && delivery.PersonIds.Contains(person.Id)).ToList();
            if (recipients.Count == 0)
                continue;

            bool isByAgent = !delivery.ShouldIncludeActor && actor.IsAgent && delivery.Notice.ActorId == actor.PersonId;
            foreach (INoticeChannel channel in channels)
                await channel.DeliverAsync(delivery.Notice with { IsByAgent = isByAgent, RequesterId = task?.RequesterId, AssigneeId = task?.AssigneeId }, recipients, cancellationToken);
        }
    }

    private async Task ProduceTeamRoutingNoticeAsync(TaskItem task, TeamRoutingNotice routing, CancellationToken cancellationToken)
    {
        long[] recipients = await TeamLeadersOrAncestorLeadsAsync(routing.TeamId, exceptPersonId: null, cancellationToken);
        if (recipients.Length == 0)
            return;

        Notice notice = new() { Kind = routing.Kind, ActorId = actor.RequirePersonId(), TaskId = task.Id, At = clock.GetUtcNow(), TeamId = routing.TeamId };
        await DeliverAsync([new Delivery(notice, recipients)], cancellationToken);
    }

    private sealed record Addressed(long TeamId, long PersonId);

    private sealed record Delivery(Notice Notice, long[] PersonIds, bool ShouldIncludeActor = false);

    private readonly record struct TeamRoutingNotice(long TeamId, NoticeKind Kind);
}
