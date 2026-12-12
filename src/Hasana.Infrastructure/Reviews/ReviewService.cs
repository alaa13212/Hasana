using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ReviewService(HasanaDbContext db, ITaskAccess tasks, ITaskReviews reviews, ITeamRights rights, IActivityLog activity, INoticeProducer notices, ICurrentSession session, TimeProvider clock) : IReviewService
{
    public async Task RequestApprovalAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskNotReviewed);

        if (await db.WorkReviews.AnyAsync(review => review.TaskId == task.Id, cancellationToken))
            throw new RefusedException(Refusal.ReviewAlreadyRequested);

        long authorId = session.RequirePersonId();
        if (VerdictRule.Check(new ReviewRequest(authorId, form.ReviewerIds, form.Rule, form.ApprovalsAsked)) is { } denial)
            throw new RefusedException(RefusalOf(denial));

        await RequireReviewersAsync(task, form.ReviewerIds, cancellationToken);
        WorkReview added = new()
        {
            TaskId = task.Id,
            AuthorId = authorId,
            Rule = form.Rule,
            ApprovalsAsked = form.IsCounted ? form.ApprovalsAsked : null,
            Reviewers = form.ReviewerIds.Select(id => new ReviewReviewer { PersonId = id }).ToList(),
        };
        db.WorkReviews.Add(added);
        DateTimeOffset now = clock.GetUtcNow();
        activity.MoveStatus(task, new StatusMove(added.Submit(now), now));
        await notices.ProduceReviewRequestedAsync(task, form.ReviewerIds, cancellationToken);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsDuplicate())
        {
            throw new RefusedException(Refusal.ReviewAlreadyRequested);
        }
    }

    public Task ChangeRequestAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            WorkReview review = await RequireReviewAsync(task, cancellationToken);
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReviewed);

            long personId = session.RequirePersonId();
            List<long> asked = review.Reviewers.Select(reviewer => reviewer.PersonId).ToList();
            if (asked.Contains(personId) || form.ReviewerIds.Contains(personId))
                throw new RefusedException(Refusal.AuthorCannotReview);

            ReviewRequest request = new(review.AuthorId, form.ReviewerIds, form.Rule, form.ApprovalsAsked);
            if (VerdictRule.Check(request) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            await RequireReviewersAsync(task, form.ReviewerIds, cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.ReviewChanged));
            if (review.Change(request) is { } status)
                activity.MoveStatus(task, new StatusMove(status, clock.GetUtcNow()));

            if (review.CurrentRound.EndedAt is null)
                await notices.ProduceReviewRequestedAsync(task, form.ReviewerIds.Except(asked).ToList(), cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task CancelRequestAsync(long taskId, CancellationToken cancellationToken) => db.ChangeResolvingConflictsAsync(async () =>
    {
        TaskItem task = await tasks.FindForChangeAsync(taskId, cancellationToken);
        WorkReview review = await RequireReviewAsync(task, cancellationToken);
        if (!review.IsPending)
            throw new RefusedException(Refusal.ReviewRoundOver);

        DateTimeOffset now = clock.GetUtcNow();
        activity.Record(task, new ActivityChange(ActivityKind.ReviewCancelled));
        activity.MoveStatus(task, new StatusMove(review.Cancel(now), now));
        await db.SaveChangesAsync(cancellationToken);
    });

    public Task ResubmitAsync(long taskId, CancellationToken cancellationToken) => db.ChangeResolvingConflictsAsync(async () =>
    {
        TaskItem task = await tasks.FindForChangeAsync(taskId, cancellationToken);
        WorkReview review = await RequireReviewAsync(task, cancellationToken);
        if (review.IsPending)
            throw new RefusedException(Refusal.ReviewStillPending);

        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskNotReviewed);

        long authorId = session.RequirePersonId();
        if (review.Reviewers.Any(reviewer => reviewer.PersonId == authorId))
            throw new RefusedException(Refusal.AuthorCannotReview);

        List<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        review.Reviewers.RemoveAll(reviewer => eligible.All(person => person.Id != reviewer.PersonId));
        if (review.Reviewers.Count == 0)
            throw new RefusedException(Refusal.MissingReviewer);

        review.AuthorId = authorId;
        DateTimeOffset now = clock.GetUtcNow();
        activity.MoveStatus(task, new StatusMove(review.Submit(now), now));
        await notices.ProduceReviewRequestedAsync(task, review.Reviewers.Select(reviewer => reviewer.PersonId).ToList(), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    });

    public async Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            WorkReview review = await RequireReviewAsync(task, cancellationToken);
            long personId = session.RequirePersonId();
            if (review.Check(new VerdictAttempt(personId, form.Verdict, form.Round)) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            DateTimeOffset now = clock.GetUtcNow();
            ReviewVerdict verdict = new() { ReviewerId = personId, Kind = form.Verdict, Comment = form.Comment.Trim(), At = now };
            if (review.Answer(verdict) is { } status)
                activity.MoveStatus(task, new StatusMove(status, now));

            await notices.ProduceVerdictAsync(task, verdict, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<IReadOnlyList<PersonSummary>> GetCandidatesAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!await tasks.CanChangeAsync(task, cancellationToken))
            return [];

        long personId = session.RequirePersonId();
        return (await ReadEligibleAsync(task, cancellationToken)).Where(person => person.Id != personId).ToList();
    }

    private static Refusal RefusalOf(ReviewRequestDenial denial) => denial switch
    {
        ReviewRequestDenial.NoReviewers => Refusal.MissingReviewer,
        ReviewRequestDenial.ReviewerTwice => Refusal.DuplicateReviewer,
        ReviewRequestDenial.AuthorReviews => Refusal.AuthorCannotReview,
        ReviewRequestDenial.ApprovalCount => Refusal.InvalidApprovalCount,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    private static Refusal RefusalOf(VerdictDenial denial) => denial switch
    {
        VerdictDenial.NotAReviewer => Refusal.NotAReviewer,
        VerdictDenial.RoundOver => Refusal.ReviewRoundOver,
        VerdictDenial.AlreadyAnswered => Refusal.VerdictAlreadyGiven,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    private async Task<WorkReview> RequireReviewAsync(TaskItem task, CancellationToken cancellationToken)
    {
        WorkReview review = await reviews.FindAsync(task.Id, cancellationToken) ?? throw new RefusedException(Refusal.NoReview);
        await db.Entry(task).ReloadAsync(cancellationToken);
        return review;
    }

    /// <summary>Refuses unless every one of <paramref name="reviewerIds" /> is an active person who may review <paramref name="task" />.</summary>
    private async Task RequireReviewersAsync(TaskItem task, IReadOnlyList<long> reviewerIds, CancellationToken cancellationToken)
    {
        if (await db.People.CountAsync(person => reviewerIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != reviewerIds.Count)
            throw new RefusedException(Refusal.UnknownPerson);

        List<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        if (reviewerIds.Any(id => eligible.All(person => person.Id != id)))
            throw new RefusedException(Refusal.GuestCannotReview);
    }

    /// <summary>The active people who may review <paramref name="task" />, which needs its project loaded, by name.</summary>
    private async Task<List<PersonSummary>> ReadEligibleAsync(TaskItem task, CancellationToken cancellationToken)
    {
        long[] teamIds = [task.Project.TeamId, task.AssigningTeamId];
        List<TeamMembership> guests = await db.TeamMemberships.AsNoTracking()
            .Where(membership => teamIds.Contains(membership.TeamId) && membership.Role == TeamRole.Guest)
            .ToListAsync(cancellationToken);
        List<long> barred = new();
        foreach (TeamMembership seat in guests)
        {
            if (!VerdictRule.MayReview(await rights.GetAsync(seat.PersonId, seat.TeamId, cancellationToken)))
                barred.Add(seat.PersonId);
        }

        List<Person> people = await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null && !barred.Contains(person.Id))
            .OrderBy(person => person.Name).ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }
}
