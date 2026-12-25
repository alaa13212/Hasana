using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class DecisionRequestService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, ITaskReviews reviews, ITaskReviewers reviewers, IReviewTypes types, ITeamRights rights, IWorkingCalendarService calendars, IReviewFollowUp followUp, INoticeProducer notices, IMentionFollowing following, IMarkdownText markdown, ICurrentSession session, TimeProvider clock) : IDecisionRequestService
{
    public async Task AskAsync(DecisionRequestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText context = TextLimit.OF_DECISION_CONTEXT.Store(form.Context, markdown, cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReviewed);

            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            long authorId = session.RequirePersonId();
            DecisionRequest? sentBack = form.DecisionRequestId is { } id ? Require(state, id) : null;
            if (sentBack is not null)
                sentBack.CheckAskAgain(new ReviewViewer(authorId, CanChange: true, task.IsClosed)).ThrowIfDenied();

            TypeOffer? offer = sentBack is null && form.TypeId is { } typeId ? await types.RequireOfferedAsync(new TypeChoice(task, typeId, ReviewKind.DecisionRequest), cancellationToken) : null;
            List<MentionLink> mentioned = context.Value.Mentions(cancellationToken).Except(sentBack?.CurrentRound.Context.Mentions(cancellationToken) ?? []).ToList();
            DateOnly defaultAnswerBy = await DefaultAnswerByAsync(sentBack?.CurrentRound.AnswerDue.WorkingDays ?? offer?.Type.DueWorkingDays, cancellationToken);
            DecisionTerms terms = await TermsOfAsync(new Asking(task, authorId, defaultAnswerBy, clock.GetUtcNow(), sentBack?.CurrentRound.DeciderId ?? offer?.PersonBeforeId) { Context = context }, form, cancellationToken);
            DecisionRequest request = sentBack ?? new DecisionRequest { TaskId = task.Id };
            if (offer?.Type is { } type)
            {
                request.TypeId = type.Id;
                request.TypeName = type.Name;
                request.Outcomes = type.Outcomes with { };
            }

            if (sentBack is null)
                task.DecisionRequests.Add(request);

            ReviewTransition transition = new ReviewedTask(task, state).AskDecisionRequest(request, new DecisionAsking(terms, new DecisionStart(authorId, clock.GetUtcNow()), form.IsRequired));
            await followUp.ApplyAsync(task, transition, cancellationToken);

            await TellAskedAsync(task, request.CurrentRound, cancellationToken);
            await TellMentionedAsync(task, new DecisionMentions(request.CurrentRound, mentioned, AskedBy(request.CurrentRound)), cancellationToken);
        }, cancellationToken);
    }

    public async Task ChangeAsync(DecisionRequestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText context = TextLimit.OF_DECISION_CONTEXT.Store(form.Context, markdown, cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest request = Require(state, form.DecisionRequestId ?? 0);
            long personId = session.RequirePersonId();
            request.CheckChange(new ReviewViewer(personId, CanChange: true, task.IsClosed)).ThrowIfDenied();

            DecisionRound round = request.CurrentRound;
            long? previousDeciderId = round.DeciderId;
            long? previousTeamId = round.TeamId;
            List<MentionLink> mentioned = context.Value.Mentions(cancellationToken).Except(round.Context.Mentions(cancellationToken)).ToList();
            if (personId == form.DeciderId)
                throw new RefusedException(Refusal.AuthorCannotDecide);

            DecisionTerms terms = await TermsOfAsync(new Asking(task, personId, round.AnswerBy, round.AnswerStartedAt, previousDeciderId) { Context = context }, form, cancellationToken);
            ReviewTransition transition = new ReviewedTask(task, state).ChangeDecisionRequest(request, new DecisionChange(terms, form.IsRequired, clock.GetUtcNow()));
            await followUp.ApplyAsync(task, transition, cancellationToken);
            if (terms.DeciderId is { } deciderId && deciderId != previousDeciderId)
                await notices.ProduceDecisionRequestedAsync(task, new DecisionAsk(request.CurrentRound, deciderId), cancellationToken);
            else if (terms.TeamId is { } teamId && teamId != previousTeamId)
                await notices.ProduceTeamDecisionRequestedAsync(task, new TeamDecisionAsk(request.CurrentRound, teamId), cancellationToken);

            await TellMentionedAsync(task, new DecisionMentions(request.CurrentRound, mentioned, request.CurrentRound.DeciderId == previousDeciderId ? [] : AskedBy(request.CurrentRound)), cancellationToken);
        }, cancellationToken);
    }

    public async Task DecideAsync(DecideForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText words = TextLimit.OF_DECISION_ANSWER.Store(form.Answer, markdown, cancellationToken);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest request = Require(state, form.DecisionRequestId);
            DecisionAttempt attempt = new(session.RequirePersonId(), form.Outcome, form.OptionId, form.Version, words.Value);
            if (request.Check(attempt) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            await db.HoldPersonSharedAsync(attempt.DeciderId, cancellationToken);
            if (await reviewers.FindBarAsync(task, attempt.DeciderId, cancellationToken) is { } bar)
                throw new RefusedException(bar == ReviewerBar.Guest ? Refusal.GuestCannotDecide : Refusal.PersonDeactivated);

            ReviewTransition transition = new ReviewedTask(task, state).Decide(request, new DecisionTaking(attempt, clock.GetUtcNow()));
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await notices.ProduceDecisionAsync(task, request.CurrentRound, cancellationToken);
            long[] told = task.AssigneeId is { } assigneeId ? [request.CurrentRound.AuthorId, assigneeId] : [request.CurrentRound.AuthorId];
            await TellMentionedAsync(task, new DecisionMentions(request.CurrentRound, words.Value.Mentions(cancellationToken), told) { IsInAnswer = true }, cancellationToken);
        }, cancellationToken);
    }

    public Task WithdrawAsync(WithdrawDecisionRequestForm form, CancellationToken cancellationToken) => changes.ChangeTaskAsync(form.TaskId, async task =>
    {
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        DecisionRequest request = Require(state, form.DecisionRequestId);
        request.CheckWithdraw(new ReviewViewer(session.RequirePersonId(), CanChange: true, task.IsClosed)).ThrowIfDenied();

        ReviewTransition transition = new ReviewedTask(task, state).WithdrawDecisionRequest(request, clock.GetUtcNow());
        await followUp.ApplyAsync(task, transition, cancellationToken);
    }, cancellationToken);

    public async Task RouteAsync(RouteDecisionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest request = Require(state, form.DecisionRequestId);
            long callerId = session.RequirePersonId();
            long targetId = form.TargetId!.Value;
            bool canRoute = request.CurrentRound.TeamId is { } teamId && (await rights.GetAsync(callerId, teamId, cancellationToken)).Has(TeamRight.Dispatch);
            request.CheckRoute(new ReviewViewer(callerId, CanChange: false, task.IsClosed, canRoute), targetId).ThrowIfDenied();

            string teamName = await reviewers.PrepareRoutingAsync(task,
                new RoutingValidation(request.CurrentRound.TeamId!.Value, request.CurrentRound.AuthorId, targetId, []),
                cancellationToken);
            ReviewTransition transition = new ReviewedTask(task, state).RouteDecision(request, new ReviewRouting(targetId, teamName, clock.GetUtcNow()));
            request.StartAnswerByOver(await calendars.ReadCalendarAsync(clock, cancellationToken));
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await notices.ProduceDecisionRequestedAsync(task, new DecisionAsk(request.CurrentRound, targetId), cancellationToken);
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<PersonSummary>> GetRouteCandidatesAsync(long taskId, long decisionRequestId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        DecisionRequest request = Require(state, decisionRequestId);
        if (request.CurrentRound.TeamId is not { } teamId || !request.IsWaiting)
            return [];

        if (!(await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(TeamRight.Dispatch))
            return [];

        return await reviewers.ReadTeamCandidatesAsync(task, new TeamRoutingTarget(teamId, request.CurrentRound.AuthorId, []), cancellationToken);
    }

    private static DecisionRequest Require(TaskReviewState state, long decisionId) =>
        state.DecisionRequests.SingleOrDefault(decision => decision.Id == decisionId) ?? throw new RefusedException(Refusal.UnknownDecision);

    private static Refusal RefusalOf(DecisionDenial denial) => denial switch
    {
        DecisionDenial.NotTheDecider => Refusal.NotTheDecider,
        DecisionDenial.NotWaiting => Refusal.DecisionNotWaiting,
        DecisionDenial.Changed => Refusal.DecisionChanged,
        DecisionDenial.UnknownOption => Refusal.UnknownOption,
        DecisionDenial.DeclineNotOffered => Refusal.DeclineNotOffered,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    private async Task<DateOnly> DefaultAnswerByAsync(int? workingDays, CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return ReviewDue.Again(calendar, workingDays ?? ReviewDue.DEFAULT_WORKING_DAYS).Date;
    }

    private async Task TellAskedAsync(TaskItem task, DecisionRound round, CancellationToken cancellationToken)
    {
        if (round.DeciderId is { } deciderId)
            await notices.ProduceDecisionRequestedAsync(task, new DecisionAsk(round, deciderId), cancellationToken);
        else if (round.TeamId is { } teamId)
            await notices.ProduceTeamDecisionRequestedAsync(task, new TeamDecisionAsk(round, teamId), cancellationToken);
    }

    /// <summary>The id of the person asked to decide <paramref name="round" />, if a person is.</summary>
    private static long[] AskedBy(DecisionRound round) => round.DeciderId is { } deciderId ? [deciderId] : [];

    /// <summary>Makes the people <paramref name="mentions" /> name Followers of the task, and tells them.</summary>
    private async Task TellMentionedAsync(TaskItem task, DecisionMentions mentions, CancellationToken cancellationToken)
    {
        await following.FollowMentionedPeopleAsync([new MentioningTask(task.Id, mentions.Mentioned)], cancellationToken);
        await notices.ProduceDecisionMentionsAsync(task, mentions, cancellationToken);
    }

    /// <summary>What the form asks, refused unless the decider or team may decide on the task and no two options share a name.</summary>
    private async Task<DecisionTerms> TermsOfAsync(Asking asking, DecisionRequestForm form, CancellationToken cancellationToken)
    {
        if (form.DeciderId is null && form.TeamId is null)
            throw new RefusedException(Refusal.MissingDecider);

        if (form.DeciderId is not null && form.TeamId is not null)
            throw new RefusedException(Refusal.ReviewReviewerNotAllowed);

        if (form.TeamId is { } teamId)
        {
            if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
                throw new RefusedException(Refusal.UnknownTeam);
        }
        else
        {
            long deciderId = form.DeciderId!.Value;
            if (deciderId == asking.AuthorId)
                throw new RefusedException(Refusal.AuthorCannotDecide);

            if (!await db.People.AnyAsync(person => person.Id == deciderId && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            if ((await reviewers.ReadEligibleAsync(asking.Task, cancellationToken)).All(person => person.Id != deciderId))
                throw new RefusedException(Refusal.GuestCannotDecide);

            if (deciderId != asking.AllowedDeciderId && (await reviewers.ReadDirectCandidatesAsync(asking.Task, asking.AuthorId, cancellationToken)).All(person => person.Id != deciderId))
                throw new RefusedException(Refusal.ReviewReviewerNotAllowed);
        }

        List<DecisionOptionTerms> options = form.Options.Select(option => new DecisionOptionTerms(option.Name.Trim(), option.TradeOff.Trim())).ToList();
        if (options.Select(option => option.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count)
            throw new RefusedException(Refusal.DuplicateOption);

        DateOnly answerBy = form.AnswerBy ?? asking.AnswerBy;
        ReviewDue due = ReviewDue.On(await calendars.ReadCalendarAsync(clock, cancellationToken), (asking.StartedAt, answerBy));
        return new DecisionTerms(form.Question.Trim(), asking.Context.Value, options, form.DeciderId, due, form.TeamId);
    }

    /// <summary>The task asked about, who asks for the round, the date it is wanted by when the form names none, when that date last started and any decider allowed beside those the Author may name: the kept one, or the person a type asks.</summary>
    private readonly record struct Asking(TaskItem Task, long AuthorId, DateOnly AnswerBy, DateTimeOffset StartedAt, long? AllowedDeciderId = null)
    {
        /// <summary>What the decider should know, as stored.</summary>
        public required StoredText Context { get; init; }
    }
}
