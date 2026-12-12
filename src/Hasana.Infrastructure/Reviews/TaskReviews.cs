using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviews(HasanaDbContext db, ICurrentSession session) : ITaskReviews
{
    public Task<WorkReview?> FindAsync(long taskId, CancellationToken cancellationToken) =>
        db.WorkReviews
            .Include(review => review.Deliverables.OrderBy(deliverable => deliverable.Id)).ThenInclude(deliverable => deliverable.Reviewers)
            .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Verdicts)
            .AsSplitQuery()
            .SingleOrDefaultAsync(review => review.TaskId == taskId, cancellationToken);

    public async Task<TaskReviewState> FindStateAsync(TaskItem task, CancellationToken cancellationToken)
    {
        WorkReview? review = await FindAsync(task.Id, cancellationToken);
        List<DecisionRequest> decisions = await db.DecisionRequests
            .Include(decision => decision.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Options.OrderBy(option => option.Position))
            .Where(decision => decision.TaskId == task.Id)
            .OrderBy(decision => decision.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        return new TaskReviewState(review, decisions, task.Project.ShouldCompleteOnApproval);
    }

    public async Task<IReadOnlyList<DecisionRequestView>> ReadDecisionsAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        List<DecisionRequest> decisions = await db.DecisionRequests.AsNoTrackingWithIdentityResolution()
            .Include(decision => decision.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Author)
            .Include(decision => decision.Rounds).ThenInclude(round => round.Decider)
            .Include(decision => decision.Rounds).ThenInclude(round => round.Options.OrderBy(option => option.Position))
            .Where(decision => decision.TaskId == task.Id)
            .OrderBy(decision => decision.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        Viewer viewer = new(session.RequirePersonId(), canChange);
        return decisions.Select(decision => ViewOf(decision, viewer)).ToList();
    }

    public async Task<WorkReviewView?> ReadAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        WorkReview? review = await db.WorkReviews.AsNoTrackingWithIdentityResolution()
            .Include(item => item.Deliverables.OrderBy(deliverable => deliverable.Id)).ThenInclude(deliverable => deliverable.Reviewers).ThenInclude(reviewer => reviewer.Person)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Author)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Verdicts.OrderBy(verdict => verdict.Id)).ThenInclude(verdict => verdict.Reviewer)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
        if (review is null)
            return null;

        long personId = session.RequirePersonId();
        bool isReviewer = review.Deliverables.Any(deliverable => IsAsked(deliverable, personId));
        bool canAmend = canChange && !task.IsClosed;
        List<DeliverableView> deliverables = review.Deliverables.Select(deliverable => ViewOf(deliverable, new Viewer(personId, canAmend))).ToList();
        return new WorkReviewView(review.Outcome, review.IsWithdrawn, deliverables, canAmend && !isReviewer, canChange && review.IsPending);
    }

    private static DecisionRequestView ViewOf(DecisionRequest decision, Viewer viewer)
    {
        bool isDecider = decision.CurrentRound.DeciderId == viewer.PersonId;
        return new DecisionRequestView(decision.Id, decision.Version, decision.IsRequired, decision.IsWaiting, decision.IsOpen, decision.IsDecided,
            decision.Rounds.Select(ViewOf).ToList(),
            decision.IsWaiting && isDecider,
            viewer.CanAmend && decision.IsWaiting && !isDecider,
            viewer.CanAmend && decision.IsSentBack,
            viewer.CanAmend && decision.IsOpen);
    }

    private static DecisionRoundView ViewOf(DecisionRound round) =>
        new(round.Number, PersonSummary.From(round.Author), PersonSummary.From(round.Decider), round.Question, round.Context, round.AnswerBy,
            round.Options.Select(option => new DecisionOptionView(option.Id, option.Name, option.TradeOff, option.IsChosen)).ToList(),
            round.AskedAt, round.Outcome, round.Answer, round.DecidedAt);

    private static bool IsAsked(Deliverable deliverable, long personId) => deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId);

    private static DeliverableView ViewOf(Deliverable deliverable, Viewer viewer)
    {
        List<ReviewReviewer> reviewers = deliverable.Reviewers
            .OrderBy(reviewer => reviewer.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(reviewer => reviewer.PersonId)
            .ToList();
        HashSet<long> waiting = deliverable.WaitingOn.ToHashSet();
        bool isAsked = IsAsked(deliverable, viewer.PersonId);
        return new DeliverableView(deliverable.Id, deliverable.Name, deliverable.IsOptional, deliverable.Rule, deliverable.Outcome, deliverable.IsOver,
            deliverable.Approvals, deliverable.ApprovalsNeeded,
            reviewers.Select(reviewer => new ReviewerView(PersonSummary.From(reviewer.Person), deliverable.StandingOf(reviewer.PersonId),
                deliverable.IsFromEarlierRound(reviewer.PersonId), reviewer.IsRequired)).ToList(),
            reviewers.Where(reviewer => waiting.Contains(reviewer.PersonId)).Select(reviewer => PersonSummary.From(reviewer.Person)).ToList(),
            deliverable.Rounds.Select(ViewOf).ToList(),
            isAsked && !deliverable.IsOver && !deliverable.HasAnswered(viewer.PersonId),
            viewer.CanAmend && !isAsked && !deliverable.IsPending, deliverable.ApprovalsAsked);
    }

    private static ReviewRoundView ViewOf(ReviewRound round) =>
        new(round.Number, PersonSummary.From(round.Author), round.SubmittedAt,
            round.Verdicts.Select(verdict => new VerdictView(PersonSummary.From(verdict.Reviewer), verdict.Kind, verdict.Comment, verdict.At)).ToList());

    /// <summary>The person looking, and whether they may change an open task.</summary>
    private readonly record struct Viewer(long PersonId, bool CanAmend);
}
