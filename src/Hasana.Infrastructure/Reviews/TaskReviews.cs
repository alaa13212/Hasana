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
            .Include(review => review.Reviewers)
            .Include(review => review.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Verdicts)
            .AsSplitQuery()
            .SingleOrDefaultAsync(review => review.TaskId == taskId, cancellationToken);

    public async Task<WorkReviewView?> ReadAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        WorkReview? review = await db.WorkReviews.AsNoTracking()
            .Include(item => item.Author)
            .Include(item => item.Reviewers).ThenInclude(reviewer => reviewer.Person)
            .Include(item => item.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Verdicts.OrderBy(verdict => verdict.Id)).ThenInclude(verdict => verdict.Reviewer)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
        if (review is null)
            return null;

        long personId = session.RequirePersonId();
        bool isReviewer = review.Reviewers.Any(reviewer => reviewer.PersonId == personId);
        List<PersonSummary> reviewers = review.Reviewers
            .Select(reviewer => reviewer.Person)
            .OrderBy(person => person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(person => person.Id)
            .Select(PersonSummary.From)
            .ToList();
        HashSet<long> waiting = review.WaitingOn.ToHashSet();
        bool isOver = review.CurrentRound.EndedAt is not null;
        return new WorkReviewView(PersonSummary.From(review.Author), review.Rule, review.Approvals, review.ApprovalsNeeded, review.Outcome, isOver,
            reviewers, reviewers.Where(person => waiting.Contains(person.Id)).ToList(), review.Rounds.Select(ViewOf).ToList(),
            !isOver && waiting.Contains(personId),
            canChange && !task.IsClosed && !isReviewer && !review.IsPending,
            canChange && !task.IsClosed && !isReviewer,
            canChange && review.IsPending);
    }

    private static ReviewRoundView ViewOf(ReviewRound round) =>
        new(round.Number, round.SubmittedAt,
            round.Verdicts.Select(verdict => new VerdictView(PersonSummary.From(verdict.Reviewer), verdict.Kind, verdict.Comment, verdict.At)).ToList());
}
