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
            .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Attachments)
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
            .Include(decision => decision.Rounds).ThenInclude(round => round.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .Where(decision => decision.TaskId == task.Id)
            .OrderBy(decision => decision.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        ReviewViewer viewer = new(session.RequirePersonId(), canChange, task.IsClosed);
        return decisions.Select(decision => ViewOf(decision, viewer)).ToList();
    }

    public async Task<WorkReviewView?> ReadAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        WorkReview? review = await db.WorkReviews.AsNoTrackingWithIdentityResolution()
            .Include(item => item.Deliverables.OrderBy(deliverable => deliverable.Id)).ThenInclude(deliverable => deliverable.Reviewers).ThenInclude(reviewer => reviewer.Person)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Author)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Verdicts.OrderBy(verdict => verdict.Id)).ThenInclude(verdict => verdict.Reviewer)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
        if (review is null)
            return null;

        ReviewViewer viewer = new(session.RequirePersonId(), canChange, task.IsClosed);
        WorkReviewRights rights = review.RightsFor(viewer);
        List<DeliverableView> deliverables = review.Deliverables.Select(deliverable => ViewOf(deliverable, viewer)).ToList();
        return new WorkReviewView(review.Outcome, review.IsWithdrawn, deliverables, rights.CanChange, rights.CanCancel);
    }

    private static DecisionRequestView ViewOf(DecisionRequest decision, ReviewViewer viewer)
    {
        DecisionRights rights = decision.RightsFor(viewer);
        return new DecisionRequestView(decision.Id, decision.Version, decision.IsRequired, decision.IsWaiting, decision.IsOpen, decision.IsDecided,
            decision.Rounds.Select(round => ViewOf(round, rights.CanAttach && round == decision.CurrentRound)).ToList(),
            rights.CanAnswer,
            rights.CanChange,
            rights.CanAskAgain,
            rights.CanWithdraw,
            rights.CanAttach);
    }

    private static DecisionRoundView ViewOf(DecisionRound round, bool canRemove) =>
        new(round.Number, PersonSummary.From(round.Author), PersonSummary.From(round.Decider), round.Question, round.Context, round.AnswerBy,
            round.Options.Select(option => new DecisionOptionView(option.Id, option.Name, option.TradeOff, option.IsChosen)).ToList(),
            round.AskedAt, round.Outcome, round.Answer, round.DecidedAt, round.Attachments.ToViews(_ => canRemove));

    private static DeliverableView ViewOf(Deliverable deliverable, ReviewViewer viewer)
    {
        List<ReviewReviewer> reviewers = deliverable.Reviewers
            .OrderBy(reviewer => reviewer.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(reviewer => reviewer.PersonId)
            .ToList();
        HashSet<long> waiting = deliverable.WaitingOn.ToHashSet();
        DeliverableRights rights = deliverable.RightsFor(viewer);
        ReviewRound current = deliverable.CurrentRound;
        return new DeliverableView(deliverable.Id, deliverable.Name, deliverable.IsOptional, deliverable.Rule, deliverable.Outcome, deliverable.IsOver,
            deliverable.Approvals, deliverable.ApprovalsNeeded,
            reviewers.Select(reviewer => new ReviewerView(PersonSummary.From(reviewer.Person), deliverable.StandingOf(reviewer.PersonId),
                deliverable.IsFromEarlierRound(reviewer.PersonId), reviewer.IsRequired, deliverable.IsApprovedBeforeChange(reviewer.PersonId))).ToList(),
            reviewers.Where(reviewer => waiting.Contains(reviewer.PersonId)).Select(reviewer => PersonSummary.From(reviewer.Person)).ToList(),
            deliverable.Rounds.Select(round => ViewOf(round, rights.CanAttach && round == current)).ToList(),
            rights.CanAnswer,
            rights.CanResubmit, deliverable.ApprovalsAsked, rights.CanAttach);
    }

    private static ReviewRoundView ViewOf(ReviewRound round, bool canRemove) =>
        new(round.Number, PersonSummary.From(round.Author), round.SubmittedAt,
            round.Verdicts.Select(verdict => new VerdictView(PersonSummary.From(verdict.Reviewer), verdict.Kind, verdict.Comment, verdict.At,
                verdict.Kind == Verdict.Approve && verdict.Revision < round.Revision)).ToList(),
            round.Attachments.ToViews(_ => canRemove), round.Revision);
}
