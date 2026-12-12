using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class DecisionService(HasanaDbContext db, ITaskAccess tasks, ITaskReviews reviews, ITaskReviewers reviewers, IWorkingCalendarService calendars, IActivityLog activity, INoticeProducer notices, ICurrentSession session, TimeProvider clock) : IDecisionService
{
    public async Task AskAsync(DecisionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReviewed);

            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest? sentBack = form.DecisionId is { } id ? Require(state, id) : null;
            if (sentBack is { IsSentBack: false })
                throw new RefusedException(Refusal.DecisionNotSentBack);

            long authorId = session.RequirePersonId();
            DecisionTerms terms = await TermsOfAsync(new Asking(task, authorId, await DefaultAnswerByAsync(cancellationToken)), form, cancellationToken);
            DecisionRequest request = sentBack ?? new DecisionRequest { TaskId = task.Id };
            if (sentBack is null)
            {
                db.DecisionRequests.Add(request);
                state = state with { Decisions = [.. state.Decisions, request] };
            }

            DateTimeOffset now = clock.GetUtcNow();
            request.Require(form.IsRequired);
            request.Ask(terms, new DecisionStart(authorId, now));
            if (state.Status is not (WorkStatus.ChangesRequested or WorkStatus.ReviewRejected))
                activity.MoveStatus(task, new StatusMove(WorkStatus.AwaitingDecision, now));

            await notices.ProduceDecisionRequestedAsync(task, terms.DeciderId, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task ChangeAsync(DecisionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest request = Require(state, form.DecisionId ?? 0);
            if (!request.IsWaiting)
                throw new RefusedException(Refusal.DecisionNotWaiting);

            DecisionRound round = request.CurrentRound;
            long previousDeciderId = round.DeciderId;
            long personId = session.RequirePersonId();
            if (personId == previousDeciderId || personId == form.DeciderId)
                throw new RefusedException(Refusal.AuthorCannotDecide);

            DecisionTerms terms = await TermsOfAsync(new Asking(task, round.AuthorId, round.AnswerBy), form, cancellationToken);
            StatusMove before = new(state.Status, clock.GetUtcNow());
            request.Require(form.IsRequired);
            request.Change(terms);
            activity.Record(task, new ActivityChange(ActivityKind.DecisionChanged, To: terms.Question));
            activity.FollowReviewsFrom(new ReviewedTask(task, state), before);
            if (terms.DeciderId != previousDeciderId)
                await notices.ProduceDecisionRequestedAsync(task, terms.DeciderId, cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task DecideAsync(DecideForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            DecisionRequest request = Require(state, form.DecisionId);
            DecisionAttempt attempt = new(session.RequirePersonId(), form.Outcome, form.OptionId, form.Version, form.Answer.Trim());
            if (request.Check(attempt) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            StatusMove before = new(state.Status, clock.GetUtcNow());
            request.Decide(attempt, before.At);
            activity.FollowReviewsFrom(new ReviewedTask(task, state), before);
            await notices.ProduceDecisionAsync(task, request.CurrentRound, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task WithdrawAsync(WithdrawDecisionForm form, CancellationToken cancellationToken) => db.ChangeHoldingTasksAsync([form.TaskId], async () =>
    {
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        DecisionRequest request = Require(state, form.DecisionId);
        if (!request.IsOpen)
            throw new RefusedException(Refusal.DecisionNotOpen);

        StatusMove before = new(state.Status, clock.GetUtcNow());
        activity.Withdraw(task, new Withdrawal([request], before.At));
        activity.FollowReviewsFrom(new ReviewedTask(task, state), before);
        await db.SaveChangesAsync(cancellationToken);
    });

    private static DecisionRequest Require(TaskReviewState state, long decisionId) =>
        state.Decisions.SingleOrDefault(decision => decision.Id == decisionId) ?? throw new RefusedException(Refusal.UnknownDecision);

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
    private async Task<DecisionTerms> TermsOfAsync(Asking asking, DecisionForm form, CancellationToken cancellationToken)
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
