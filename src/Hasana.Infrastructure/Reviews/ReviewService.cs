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
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReviewed);

            if (await db.WorkReviews.AnyAsync(review => review.TaskId == task.Id, cancellationToken))
                throw new RefusedException(Refusal.ReviewAlreadyRequested);

            long authorId = session.RequirePersonId();
            List<long> required = await ReadRequiredAsync(task, await ReadEligibleAsync(task, cancellationToken), cancellationToken);
            List<DeliverableTerms> asked = form.Deliverables.Select(deliverable => TermsOf(deliverable, new Seating(required, authorId))).ToList();
            Require(asked);
            await RequireReviewersAsync(task, NamedIn(form), cancellationToken);
            WorkReview added = new() { TaskId = task.Id };
            db.WorkReviews.Add(added);
            DateTimeOffset now = clock.GetUtcNow();
            foreach (DeliverableTerms terms in asked)
            {
                Deliverable deliverable = new();
                deliverable.Apply(terms);
                added.Add(deliverable, new RoundStart(authorId, now, task.Project.ShouldCountStaleApprovals));
            }

            activity.MoveStatus(task, new StatusMove(added.StatusWhen(task.Project.ShouldCompleteOnApproval), now));
            await notices.ProduceReviewRequestedAsync(task, asked.SelectMany(terms => terms.ReviewerIds).Distinct().ToList(), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task ChangeRequestAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
            WorkReview review = await RequireReviewAsync(task, cancellationToken);
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReviewed);

            long personId = session.RequirePersonId();
            HashSet<(long Deliverable, long Person)> before = SeatsOf(review);
            if (before.Any(seat => seat.Person == personId) || NamedIn(form).Contains(personId))
                throw new RefusedException(Refusal.AuthorCannotReview);

            List<long> named = form.Deliverables.Select(deliverable => deliverable.Id).OfType<long>().ToList();
            if (named.Distinct().Count() != named.Count || named.Any(id => review.Deliverables.All(deliverable => deliverable.Id != id)))
                throw new RefusedException(Refusal.UnknownDeliverable);

            List<long> required = await ReadRequiredAsync(task, await ReadEligibleAsync(task, cancellationToken), cancellationToken);
            List<(Deliverable? Existing, DeliverableTerms Terms)> asked = form.Deliverables.Select(deliverableForm =>
            {
                Deliverable? existing = review.Deliverables.SingleOrDefault(deliverable => deliverable.Id == deliverableForm.Id);
                return (existing, TermsOf(deliverableForm, new Seating(required, existing?.CurrentRound.AuthorId ?? personId)));
            }).ToList();
            Require(asked.Select(pair => pair.Terms).ToList());
            List<Deliverable> removed = review.Deliverables.Where(deliverable => !named.Contains(deliverable.Id)).ToList();
            if (removed.Any(deliverable => deliverable.HasVerdicts))
                throw new RefusedException(Refusal.DeliverableHasVerdicts);

            if (asked.Any(pair => pair.Terms.IsOptional && pair.Existing is { IsOptional: false, HasOpenObjection: true }))
                throw new RefusedException(Refusal.DeliverableSentBack);

            await RequireReviewersAsync(task, NamedIn(form), cancellationToken);
            activity.Record(task, new ActivityChange(ActivityKind.ReviewChanged));
            DateTimeOffset now = clock.GetUtcNow();
            bool isCompletedByApproval = task.Project.ShouldCompleteOnApproval;
            WorkStatus status = review.StatusWhen(isCompletedByApproval);
            bool isWithdrawn = review.IsWithdrawn;
            foreach (Deliverable deliverable in removed)
                review.Remove(deliverable);

            foreach ((Deliverable? existing, DeliverableTerms terms) in asked)
            {
                if (existing is not null)
                {
                    review.Change(existing, terms);
                    continue;
                }

                Deliverable added = new();
                added.Apply(terms);
                review.Add(added, new RoundStart(personId, now, task.Project.ShouldCountStaleApprovals, isWithdrawn));
            }

            if (review.Deliverables.Any(deliverable => !deliverable.IsOver) && review.StatusWhen(isCompletedByApproval) is { } next && next != status)
                activity.MoveStatus(task, new StatusMove(next, now));

            await db.SaveChangesAsync(cancellationToken);
            List<long> told = review.Deliverables.Where(deliverable => !deliverable.IsOver)
                .SelectMany(deliverable => deliverable.Reviewers.Where(reviewer => !before.Contains((deliverable.Id, reviewer.PersonId))).Select(reviewer => reviewer.PersonId))
                .Distinct()
                .ToList();
            await notices.ProduceReviewRequestedAsync(task, told, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task CancelRequestAsync(long taskId, CancellationToken cancellationToken) => db.ChangeHoldingTasksAsync([taskId], async () =>
    {
        TaskItem task = await tasks.FindForChangeAsync(taskId, cancellationToken);
        WorkReview review = await RequireReviewAsync(task, cancellationToken);
        if (!review.IsPending)
            throw new RefusedException(Refusal.ReviewRoundOver);

        DateTimeOffset now = clock.GetUtcNow();
        bool didWait = review.IsWaiting;
        review.Cancel(now);
        activity.Record(task, new ActivityChange(ActivityKind.ReviewCancelled));
        if (didWait && review.IsWithdrawn)
            activity.MoveStatus(task, new StatusMove(WorkStatus.InProgress, now));

        await db.SaveChangesAsync(cancellationToken);
    });

    public Task ResubmitAsync(ResubmitForm form, CancellationToken cancellationToken) => db.ChangeHoldingTasksAsync([form.TaskId], async () =>
    {
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        WorkReview review = await RequireReviewAsync(task, cancellationToken);
        Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
        if (deliverable.IsPending)
            throw new RefusedException(Refusal.ReviewStillPending);

        if (task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskNotReviewed);

        long authorId = session.RequirePersonId();
        if (deliverable.Reviewers.Any(reviewer => reviewer.PersonId == authorId))
            throw new RefusedException(Refusal.AuthorCannotReview);

        List<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        List<long> required = deliverable.IsOptional ? [] : (await ReadRequiredAsync(task, eligible, cancellationToken)).Where(id => id != authorId).ToList();
        List<long> still = deliverable.Reviewers.Select(reviewer => reviewer.PersonId).Where(id => eligible.Any(person => person.Id == id)).Union(required).ToList();
        if (still.Count == 0)
            throw new RefusedException(Refusal.MissingReviewer);

        review.Change(deliverable, new DeliverableTerms(deliverable.Name, deliverable.IsOptional, still, required, deliverable.Rule, deliverable.ApprovalsAsked));
        DateTimeOffset now = clock.GetUtcNow();
        review.Submit(deliverable, new RoundStart(authorId, now, task.Project.ShouldCountStaleApprovals));
        if (!deliverable.IsOptional)
            activity.MoveStatus(task, new StatusMove(review.StatusWhen(task.Project.ShouldCompleteOnApproval), now));

        await notices.ProduceReviewRequestedAsync(task, deliverable.WaitingOn.ToList(), cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    });

    public async Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await db.ChangeHoldingTasksAsync([form.TaskId], async () =>
        {
            TaskItem task = await tasks.RequireReadAsync(form.TaskId, cancellationToken);
            WorkReview review = await RequireReviewAsync(task, cancellationToken);
            Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
            long personId = session.RequirePersonId();
            if (deliverable.Check(new VerdictAttempt(personId, form.Verdict, form.Round)) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            DateTimeOffset now = clock.GetUtcNow();
            ReviewVerdict verdict = new() { ReviewerId = personId, Kind = form.Verdict, Comment = form.Comment.Trim(), At = now };
            bool isCompletedByApproval = task.Project.ShouldCompleteOnApproval;
            WorkStatus before = review.StatusWhen(isCompletedByApproval);
            review.Answer(deliverable, verdict);
            if (review.StatusWhen(isCompletedByApproval) is { } status && status != before)
                activity.MoveStatus(task, new StatusMove(status, now));

            await notices.ProduceVerdictAsync(task, verdict, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<ReviewRequestOptions> GetRequestOptionsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!await tasks.CanChangeAsync(task, cancellationToken))
            return new ReviewRequestOptions([], []);

        long personId = session.RequirePersonId();
        List<PersonSummary> candidates = (await ReadEligibleAsync(task, cancellationToken)).Where(person => person.Id != personId).ToList();
        List<long> required = await ReadRequiredAsync(task, candidates, cancellationToken);
        return new ReviewRequestOptions(candidates, candidates.Where(person => required.Contains(person.Id)).ToList());
    }

    private static List<long> NamedIn(RequestApprovalForm form) => form.Deliverables.SelectMany(deliverable => deliverable.ReviewerIds).Distinct().ToList();

    private static HashSet<(long Deliverable, long Person)> SeatsOf(WorkReview review) =>
        review.Deliverables.SelectMany(deliverable => deliverable.Reviewers.Select(reviewer => (deliverable.Id, reviewer.PersonId))).ToHashSet();

    /// <summary>What the form asks of a deliverable seated as <paramref name="seating" /> says, with the required reviewers added to one that is not optional.</summary>
    private static DeliverableTerms TermsOf(DeliverableForm form, Seating seating)
    {
        List<long> asked = form.IsOptional ? [] : seating.RequiredIds.Where(id => id != seating.AuthorId).ToList();
        List<long> reviewers = form.ReviewerIds.Concat(asked.Except(form.ReviewerIds)).ToList();
        if (VerdictRule.Check(new ReviewRequest(seating.AuthorId, reviewers, form.Rule, form.ApprovalsAsked)) is { } denial)
            throw new RefusedException(RefusalOf(denial));

        return new DeliverableTerms(form.Name.Trim(), form.IsOptional, reviewers, asked, form.Rule, form.ApprovalsAsked);
    }

    private static void Require(IReadOnlyList<DeliverableTerms> deliverables)
    {
        if (VerdictRule.Check(deliverables) is { } denial)
            throw new RefusedException(RefusalOf(denial));
    }

    private static Deliverable RequireDeliverable(WorkReview review, long deliverableId) =>
        review.Deliverables.SingleOrDefault(deliverable => deliverable.Id == deliverableId) ?? throw new RefusedException(Refusal.UnknownDeliverable);

    private static Refusal RefusalOf(ReviewRequestDenial denial) => denial switch
    {
        ReviewRequestDenial.NoReviewers => Refusal.MissingReviewer,
        ReviewRequestDenial.ReviewerTwice => Refusal.DuplicateReviewer,
        ReviewRequestDenial.AuthorReviews => Refusal.AuthorCannotReview,
        ReviewRequestDenial.ApprovalCount => Refusal.InvalidApprovalCount,
        ReviewRequestDenial.NoRequiredDeliverable => Refusal.NoRequiredDeliverable,
        ReviewRequestDenial.UnnamedDeliverable => Refusal.MissingDeliverableName,
        ReviewRequestDenial.DeliverableTwice => Refusal.DuplicateDeliverableName,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    private static Refusal RefusalOf(VerdictDenial denial) => denial switch
    {
        VerdictDenial.NotAReviewer => Refusal.NotAReviewer,
        VerdictDenial.RoundOver => Refusal.ReviewRoundOver,
        VerdictDenial.AlreadyAnswered => Refusal.VerdictAlreadyGiven,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    private async Task<WorkReview> RequireReviewAsync(TaskItem task, CancellationToken cancellationToken) =>
        await reviews.FindAsync(task.Id, cancellationToken) ?? throw new RefusedException(Refusal.NoReview);

    /// <summary>Refuses unless every one of <paramref name="reviewerIds" /> is an active person who may review <paramref name="task" />.</summary>
    private async Task RequireReviewersAsync(TaskItem task, IReadOnlyList<long> reviewerIds, CancellationToken cancellationToken)
    {
        if (await db.People.CountAsync(person => reviewerIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != reviewerIds.Count)
            throw new RefusedException(Refusal.UnknownPerson);

        List<PersonSummary> eligible = await ReadEligibleAsync(task, cancellationToken);
        if (reviewerIds.Any(id => eligible.All(person => person.Id != id)))
            throw new RefusedException(Refusal.GuestCannotReview);
    }

    /// <summary>The ids of the people among <paramref name="eligible" /> the owning project of <paramref name="task" /> requires.</summary>
    private async Task<List<long>> ReadRequiredAsync(TaskItem task, List<PersonSummary> eligible, CancellationToken cancellationToken)
    {
        List<long> required = await db.ProjectRequiredReviewers
            .Where(rule => rule.ProjectId == task.ProjectId)
            .Select(rule => rule.PersonId)
            .ToListAsync(cancellationToken);
        return required.Where(id => eligible.Any(person => person.Id == id)).ToList();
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

    /// <summary>Who a project requires on a deliverable, and who asks for its current round.</summary>
    private readonly record struct Seating(IReadOnlyList<long> RequiredIds, long AuthorId);
}
