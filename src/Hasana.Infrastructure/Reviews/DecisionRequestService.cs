using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class DecisionRequestService(HasanaDbContext db, IWorkChanges changes, ITaskReviews reviews, ITaskReviewers reviewers, IWorkingCalendarService calendars, IActivityLog activity, INoticeProducer notices, ICurrentSession session, TimeProvider clock) : IDecisionRequestService
{
    public async Task AskAsync(DecisionRequestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReviewed);

            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            long authorId = session.RequirePersonId();
            DecisionRequest? sentBack = form.DecisionRequestId is { } id ? Require(state, id) : null;
            if (sentBack is not null)
                sentBack.CheckAskAgain(new ReviewViewer(authorId, CanChange: true, task.IsClosed)).ThrowIfDenied();

            DecisionTerms terms = await TermsOfAsync(new Asking(task, authorId, await DefaultAnswerByAsync(cancellationToken)), form, cancellationToken);
            DecisionRequest request = sentBack ?? new DecisionRequest { TaskId = task.Id };
            if (sentBack is null)
                task.DecisionRequests.Add(request);

            ReviewTransition transition = new ReviewedTask(task, state).AskDecisionRequest(request, new DecisionAsking(terms, new DecisionStart(authorId, clock.GetUtcNow()), form.IsRequired));
            activity.Record(task, transition.Activity);

            await notices.ProduceDecisionRequestedAsync(task, terms.DeciderId, cancellationToken);
        }, cancellationToken);
    }

    public async Task ChangeAsync(DecisionRequestForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest request = Require(state, form.DecisionRequestId ?? 0);
            long personId = session.RequirePersonId();
            request.CheckChange(new ReviewViewer(personId, CanChange: true, task.IsClosed)).ThrowIfDenied();

            DecisionRound round = request.CurrentRound;
            long previousDeciderId = round.DeciderId;
            if (personId == form.DeciderId)
                throw new RefusedException(Refusal.AuthorCannotDecide);

            DecisionTerms terms = await TermsOfAsync(new Asking(task, round.AuthorId, round.AnswerBy), form, cancellationToken);
            ReviewTransition transition = new ReviewedTask(task, state).ChangeDecisionRequest(request, new DecisionChange(terms, form.IsRequired, clock.GetUtcNow()));
            activity.Record(task, transition.Activity);
            if (terms.DeciderId != previousDeciderId)
                await notices.ProduceDecisionRequestedAsync(task, terms.DeciderId, cancellationToken);
        }, cancellationToken);
    }

    public async Task DecideAsync(DecideForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest request = Require(state, form.DecisionRequestId);
            DecisionAttempt attempt = new(session.RequirePersonId(), form.Outcome, form.OptionId, form.Version, form.Answer.Trim());
            if (request.Check(attempt) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            ReviewTransition transition = new ReviewedTask(task, state).Decide(request, new DecisionTaking(attempt, clock.GetUtcNow()));
            activity.Record(task, transition.Activity);
            await notices.ProduceDecisionAsync(task, request.CurrentRound, cancellationToken);
        }, cancellationToken);
    }

    public Task WithdrawAsync(WithdrawDecisionRequestForm form, CancellationToken cancellationToken) => changes.ChangeTaskAsync(form.TaskId, async task =>
    {
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        DecisionRequest request = Require(state, form.DecisionRequestId);
        request.CheckWithdraw(new ReviewViewer(session.RequirePersonId(), CanChange: true, task.IsClosed)).ThrowIfDenied();

        ReviewTransition transition = new ReviewedTask(task, state).WithdrawDecisionRequest(request, clock.GetUtcNow());
        activity.Record(task, transition.Activity);
    }, cancellationToken);

    private static DecisionRequest Require(TaskReviewState state, long decisionId) =>
        state.DecisionRequests.SingleOrDefault(decision => decision.Id == decisionId) ?? throw new RefusedException(Refusal.UnknownDecision);

    private static Refusal RefusalOf(DecisionDenial denial) => denial switch
    {
        DecisionDenial.NotTheDecider => Refusal.NotTheDecider,
        DecisionDenial.NotWaiting => Refusal.DecisionNotWaiting,
        DecisionDenial.Changed => Refusal.DecisionChanged,
        DecisionDenial.UnknownOption => Refusal.UnknownOption,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    private async Task<DateOnly> DefaultAnswerByAsync(CancellationToken cancellationToken)
    {
        WorkingCalendar calendar = new(await calendars.GetCalendarSettingsAsync(cancellationToken), clock);
        return calendar.AddWorkingDays(calendar.Today, DecisionRound.DEFAULT_ANSWER_WORKING_DAYS);
    }

    /// <summary>What the form asks, refused unless the decider may decide on the task and no two options share a name.</summary>
    private async Task<DecisionTerms> TermsOfAsync(Asking asking, DecisionRequestForm form, CancellationToken cancellationToken)
    {
        long deciderId = form.DeciderId!.Value;
        if (deciderId == asking.AuthorId)
            throw new RefusedException(Refusal.AuthorCannotDecide);

        if (!await db.People.AnyAsync(person => person.Id == deciderId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);

        if ((await reviewers.ReadEligibleAsync(asking.Task, cancellationToken)).All(person => person.Id != deciderId))
            throw new RefusedException(Refusal.GuestCannotDecide);

        List<DecisionOptionTerms> options = form.Options.Select(option => new DecisionOptionTerms(option.Name.Trim(), option.TradeOff.Trim())).ToList();
        if (options.Select(option => option.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != options.Count)
            throw new RefusedException(Refusal.DuplicateOption);

        return new DecisionTerms(form.Question.Trim(), form.Context.Trim(), options, deciderId, form.AnswerBy ?? asking.AnswerBy);
    }

    /// <summary>The task asked about, who asks for the round, and the date it is wanted by when the form names none.</summary>
    private readonly record struct Asking(TaskItem Task, long AuthorId, DateOnly AnswerBy);
}
