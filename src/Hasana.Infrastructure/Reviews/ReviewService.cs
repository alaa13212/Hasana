using Hasana.Application.Calendar;
using Hasana.Application.Jobs;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ReviewService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, ITaskReviews reviews, ITaskReviewers reviewers, ITeamRights rights, IReviewTypes types, IDeliverableKinds kinds, IReviewFollowUp followUp, INoticeProducer notices, IWorkingCalendarService calendars, IPullRequests pulls, IJobQueue jobs, ICurrentSession session, TimeProvider clock) : IReviewService
{
    public async Task RequestApprovalAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        IReadOnlyDictionary<DeliverableForm, LinkedPullRequest> linked = await ReadLinksAsync(form.TaskId, form.Deliverables.Where(deliverable => deliverable.IsPullRequest).ToList(), cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            if (task.IsClosed)
                throw new RefusedException(Refusal.ClosedTaskNotReviewed);

            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            if (form.Deliverables.Any(deliverable => deliverable.TypeId is not null))
            {
                await AskWithTypeAsync(new TypedAsking(task, state, form), cancellationToken);
                return;
            }

            if (state.Work is not null)
                throw new RefusedException(Refusal.ReviewAlreadyRequested);

            IReadOnlyDictionary<DeliverableForm, DeliverableKind> kindOf = await RequireKindsAsync(task, form.Deliverables, cancellationToken);
            long authorId = session.RequirePersonId();
            List<long> required = await ReadRequiredAsync(task, await reviewers.ReadEligibleAsync(task, cancellationToken), cancellationToken);
            List<DeliverableTerms> asked = form.Deliverables.Select(deliverable => linked.TryGetValue(deliverable, out LinkedPullRequest? link)
                ? PullRequestTermsOf(deliverable, DefaultNameOf(form, link.Address))
                : TermsOf(deliverable, new Seating(required, authorId))).ToList();
            Require(asked);
            await RequireReviewersAsync(task, new ReviewerSelection(NamedIn(form), TeamsIn(form), authorId, new HashSet<long>()), cancellationToken);
            WorkReview added = AddReview(task);
            DateTimeOffset now = clock.GetUtcNow();
            WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
            foreach ((DeliverableForm deliverableForm, DeliverableTerms terms) in form.Deliverables.Zip(asked))
            {
                Deliverable deliverable = new() { KindId = kindOf.GetValueOrDefault(deliverableForm)?.Id };
                deliverable.Apply(terms);
                RoundStart start = new(authorId, now, task.Project.ShouldCountStaleApprovals, Due: DueOf(deliverableForm, calendar));
                if (linked.TryGetValue(deliverableForm, out LinkedPullRequest? link))
                    start = await LinkAsync(deliverable, new Linking(link, task, start), cancellationToken);

                added.Add(deliverable, start);
            }

            ReviewTransition transition = new ReviewedTask(task, state).RequestWork(added, now);
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await TellAskedAsync(task, asked, cancellationToken);
        }, cancellationToken);
    }

    public async Task ChangeRequestAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        IReadOnlyDictionary<DeliverableForm, LinkedPullRequest> linked =
            await ReadLinksAsync(form.TaskId, form.Deliverables.Where(deliverable => deliverable is { Id: null, IsPullRequest: true }).ToList(), cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            long personId = session.RequirePersonId();
            review.CheckChange(new ReviewViewer(personId, CanChange: true, task.IsClosed)).ThrowIfDenied();
            if (NamedIn(form).Contains(personId))
                throw new RefusedException(Refusal.AuthorCannotReview);

            HashSet<(long Deliverable, long Person)> before = SeatsOf(review);
            HashSet<(long Deliverable, long Team)> beforeTeams = TeamSeatsOf(review);

            List<long> named = form.Deliverables.Select(deliverable => deliverable.Id).OfType<long>().ToList();
            if (named.Distinct().Count() != named.Count || named.Any(id => review.Deliverables.All(deliverable => deliverable.Id != id)))
                throw new RefusedException(Refusal.UnknownDeliverable);

            IReadOnlyDictionary<DeliverableForm, DeliverableKind> kindOf = await RequireKindsAsync(task, form.Deliverables.Where(deliverable => deliverable.Id is null), cancellationToken);
            List<long> required = await ReadRequiredAsync(task, await reviewers.ReadEligibleAsync(task, cancellationToken), cancellationToken);
            List<(Deliverable? Existing, DeliverableTerms Terms, DeliverableForm Form)> asked = form.Deliverables.Select(deliverableForm =>
            {
                Deliverable? existing = review.Deliverables.SingleOrDefault(deliverable => deliverable.Id == deliverableForm.Id);
                DeliverableTerms terms = linked.TryGetValue(deliverableForm, out LinkedPullRequest? link)
                    ? PullRequestTermsOf(deliverableForm, DefaultNameOf(form, link.Address))
                    : existing is { IsMirrored: true, PullRequest: { } pull } && !IsNamingReviewers(deliverableForm)
                        ? PullRequestTermsOf(deliverableForm, DefaultNameOf(form, new PullRequestAddress(pull.Owner, pull.Repository, pull.Number)))
                        : TermsOf(deliverableForm, new Seating(existing?.PullRequest is null ? required : [], existing?.CurrentRound.AuthorId ?? personId));
                return (existing, existing is { TypeName.Length: > 0 } ? terms with { Name = existing.Name, IsTyped = true } : terms, deliverableForm);
            }).ToList();
            foreach ((Deliverable? existing, _, DeliverableForm deliverableForm) in asked.Where(pair => pair.Existing is not null))
                RequireLinkFits(existing!, deliverableForm.Link);

            WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
            Require(asked.Select(pair => pair.Terms).ToList());
            List<Deliverable> taken = asked.Where(pair => pair.Existing is { IsMirrored: true } && IsNamingReviewers(pair.Form)).Select(pair => pair.Existing!).ToList();
            if (taken.Any(deliverable => !deliverable.PullRequest!.IsUnreadable))
                throw new RefusedException(Refusal.GitHubDecidesReview);

            bool isReviewing = review.Deliverables.Any(deliverable => deliverable.IsReviewer(personId));
            if (isReviewing && asked.Any(pair => pair.Terms.ReviewerIds.Contains(personId)))
                throw new RefusedException(Refusal.AuthorCannotReview);

            List<Deliverable> removed = review.Deliverables.Where(deliverable => !named.Contains(deliverable.Id)).ToList();
            if (removed.Any(deliverable => deliverable.HasVerdicts))
                throw new RefusedException(Refusal.DeliverableHasVerdicts);

            long[] removedRoundIds = removed.SelectMany(deliverable => deliverable.Rounds).Select(round => round.Id).ToArray();
            if (await db.Attachments.IgnoreQueryFilters().AnyAsync(attachment => attachment.ReviewRoundId != null && removedRoundIds.Contains(attachment.ReviewRoundId.Value), cancellationToken))
                throw new RefusedException(Refusal.DeliverableHasAttachments);

            if (asked.Any(pair => pair.Terms.IsOptional && pair.Existing is { CanBecomeOptional: false }))
                throw new RefusedException(Refusal.DeliverableSentBack);

            await RequireReviewersAsync(task, new ReviewerSelection(NamedIn(form), TeamsIn(form), personId, before.Select(seat => seat.Person).ToHashSet()), cancellationToken);
            DateTimeOffset now = clock.GetUtcNow();
            bool isWithdrawn = review.IsWithdrawn;
            Dictionary<DeliverableForm, RoundStart> linking = new();
            Dictionary<DeliverableForm, Deliverable> additions = new();
            foreach ((_, DeliverableTerms terms, DeliverableForm deliverableForm) in asked.Where(pair => pair.Existing is null))
            {
                Deliverable added = new() { KindId = kindOf.GetValueOrDefault(deliverableForm)?.Id };
                added.Apply(terms);
                RoundStart start = new(personId, now, task.Project.ShouldCountStaleApprovals, isWithdrawn, DueOf(deliverableForm, calendar));
                if (linked.TryGetValue(deliverableForm, out LinkedPullRequest? link))
                    start = await LinkAsync(added, new Linking(link, task, start), cancellationToken);

                additions[deliverableForm] = added;
                linking[deliverableForm] = start;
            }

            ReviewTransition transition = new ReviewedTask(task, state).ChangeWork(() =>
            {
                foreach (Deliverable deliverable in removed)
                    review.Remove(deliverable);

                foreach ((Deliverable? existing, DeliverableTerms terms, DeliverableForm deliverableForm) in asked)
                {
                    if (existing is not null)
                    {
                        review.Change(existing, terms);
                        if (taken.Contains(existing))
                            review.Submit(existing, new RoundStart(personId, now, task.Project.ShouldCountStaleApprovals, Due: ReviewDue.Again(calendar, existing.CurrentRound.DueWorkingDays)));

                        ReviewRound round = existing.CurrentRound;
                        if (deliverableForm.DueDate is { } date && date != round.DueDate)
                            round.SetDue(ReviewDue.On(calendar, (round.DueStartedAt, date)));

                        continue;
                    }

                    review.Add(additions[deliverableForm], linking[deliverableForm]);
                }
            }, now);
            await followUp.ApplyAsync(task, transition, cancellationToken);

            await changes.SaveSoFarAsync(cancellationToken);
            if (review.Deliverables.Any(deliverable => deliverable.IsMirrored))
                await jobs.EnqueueAsync(new PullRequestRefresh(task.Id), cancellationToken);

            List<long> told = review.Deliverables.Where(deliverable => !deliverable.IsOver)
                .SelectMany(deliverable => deliverable.Reviewers.Where(reviewer => !before.Contains((deliverable.Id, reviewer.PersonId))).Select(reviewer => reviewer.PersonId))
                .Distinct()
                .ToList();
            await notices.ProduceReviewRequestedAsync(task, told, cancellationToken);
            foreach (long teamId in review.Deliverables.Where(deliverable => !deliverable.IsOver && deliverable.TeamId is { } id && !beforeTeams.Contains((deliverable.Id, id)))
                         .Select(deliverable => deliverable.TeamId!.Value).Distinct())
                await notices.ProduceTeamReviewRequestedAsync(task, teamId, cancellationToken);
        }, cancellationToken);
    }

    public Task CancelRequestAsync(long taskId, CancellationToken cancellationToken) => changes.ChangeTaskAsync(taskId, async task =>
    {
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
        review.CheckCancel(new ReviewViewer(session.RequirePersonId(), CanChange: true, task.IsClosed)).ThrowIfDenied();

        ReviewTransition transition = new ReviewedTask(task, state).CancelWork(clock.GetUtcNow());
        await followUp.ApplyAsync(task, transition, cancellationToken);
    }, cancellationToken);

    public async Task ResubmitAsync(ResubmitForm form, CancellationToken cancellationToken)
    {
        PullRequestRead? read = await ReadLinkedAsync(form, cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
            long authorId = session.RequirePersonId();
            deliverable.CheckResubmit(new ReviewViewer(authorId, CanChange: true, task.IsClosed)).ThrowIfDenied();
            if (form.Link is not null)
                RequireLinkFits(deliverable, form.Link);

            if (deliverable.IsMirrored)
            {
                await ResubmitPullRequestAsync(new MirroredResubmission(task, state, deliverable, read), cancellationToken);
                return;
            }

            IReadOnlyList<PersonSummary> eligible = await reviewers.ReadEligibleAsync(task, cancellationToken);
            List<long> required = deliverable.IsOptional || deliverable.PullRequest is not null ? [] : (await ReadRequiredAsync(task, eligible, cancellationToken)).Where(id => id != authorId).ToList();
            List<long> still = deliverable.Reviewers.Select(reviewer => reviewer.PersonId).Where(id => eligible.Any(person => person.Id == id)).Union(required).ToList();
            if (still.Count == 0)
                throw new RefusedException(Refusal.MissingReviewer);

            int? approvalsAsked = deliverable.Rule == ApprovalRule.AtLeast && deliverable.ApprovalsAsked is { } asked ? Math.Min(asked, still.Count) : deliverable.ApprovalsAsked;
            ReviewDue due = ReviewDue.Again(await calendars.ReadCalendarAsync(clock, cancellationToken), deliverable.CurrentRound.DueWorkingDays);
            ReviewTransition transition = new ReviewedTask(task, state).Resubmit(new Resubmission(
                deliverable,
                new DeliverableTerms(deliverable.Name, deliverable.IsOptional, still, required, deliverable.Rule, approvalsAsked, Link: form.Link?.Trim()),
                new RoundStart(authorId, clock.GetUtcNow(), task.Project.ShouldCountStaleApprovals, Due: due)));
            await followUp.ApplyAsync(task, transition, cancellationToken);

            await notices.ProduceReviewRequestedAsync(task, deliverable.WaitingOn.ToList(), cancellationToken);
        }, cancellationToken);
    }

    public async Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
            long personId = session.RequirePersonId();
            if (deliverable.Check(new VerdictAttempt(personId, form.Verdict, form.Round, form.Revision)) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            ReviewVerdict verdict = new() { ReviewerId = personId, Kind = form.Verdict, Comment = form.Comment.Trim(), At = clock.GetUtcNow() };
            ReviewTransition transition = new ReviewedTask(task, state).GiveVerdict(deliverable, verdict);
            await notices.ProduceVerdictAsync(task, verdict, cancellationToken);
            await followUp.ApplyAsync(task, transition, cancellationToken);

            if (verdict.Kind == Verdict.Reject && transition.Status == WorkStatus.ReviewRejected && transition.PreviousStatus != WorkStatus.ReviewRejected
                && task.RequesterId != task.AssigneeId)
                await notices.ProduceToRequesterAsync(task, NoticeKind.WorkRejected, cancellationToken);
        }, cancellationToken);
    }

    public async Task RouteDeliverableAsync(RouteDeliverableForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
            long callerId = session.RequirePersonId();
            long targetId = form.TargetId!.Value;
            bool canRoute = deliverable.TeamId is { } teamId && (await rights.GetAsync(callerId, teamId, cancellationToken)).Has(TeamRight.Dispatch);
            deliverable.CheckRoute(new ReviewViewer(callerId, CanChange: false, task.IsClosed, canRoute), targetId).ThrowIfDenied();

            string teamName = await reviewers.PrepareRoutingAsync(task,
                new RoutingValidation(deliverable.TeamId!.Value, deliverable.CurrentRound.AuthorId, targetId, deliverable.Reviewers.Select(r => r.PersonId).ToList()),
                cancellationToken);
            ReviewTransition transition = new ReviewedTask(task, state).RouteWork(deliverable, new ReviewRouting(targetId, teamName));
            deliverable.CurrentRound.StartDueOver(await calendars.ReadCalendarAsync(clock, cancellationToken));
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await notices.ProduceReviewRequestedAsync(task, [targetId], cancellationToken);
        }, cancellationToken);
    }

    public async Task HandAsync(HandReviewForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
            long callerId = session.RequirePersonId();
            long targetId = form.TargetId!.Value;
            if (deliverable.CheckHand(callerId, targetId) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            if (!await db.People.AnyAsync(person => person.Id == targetId && person.DeactivatedAt == null, cancellationToken))
                throw new RefusedException(Refusal.UnknownPerson);

            ReviewReviewer seat = deliverable.Reviewers.Single(reviewer => reviewer.PersonId == callerId);
            IReadOnlyList<PersonSummary> candidates = await reviewers.ReadHandCandidatesAsync(task,
                new HandTarget(callerId, seat.TeamId, deliverable.CurrentRound.AuthorId, deliverable.Reviewers.Select(r => r.PersonId).ToList()),
                cancellationToken);
            if (candidates.All(person => person.Id != targetId))
                throw new RefusedException(Refusal.ReviewReviewerNotAllowed);

            ReviewTransition transition = new ReviewedTask(task, state).HandWork(deliverable, new ReviewHandOff(callerId, targetId));
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await notices.ProduceReviewHandedAsync(task, new ReviewHandOffNotice(deliverable.CurrentRound.AuthorId, targetId), cancellationToken);
        }, cancellationToken);
    }

    public async Task DeclineAsync(DeclineReviewForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
            long callerId = session.RequirePersonId();
            if (deliverable.CheckDecline(callerId) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            ReviewTransition transition = new ReviewedTask(task, state).DeclineWork(deliverable, new ReviewDeclining(callerId, form.Comment.Trim(), clock.GetUtcNow()));
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await notices.ProduceReviewDeclinedAsync(task, deliverable.CurrentRound.AuthorId, cancellationToken);
        }, cancellationToken);
    }

    public async Task<ReviewRequestOptions> GetRequestOptionsAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!await tasks.CanChangeAsync(task, cancellationToken))
            return new ReviewRequestOptions([], [], []);

        long personId = session.RequirePersonId();
        IReadOnlyList<PersonSummary> eligible = await reviewers.ReadEligibleAsync(task, cancellationToken);
        IReadOnlyList<PersonSummary> candidates = await reviewers.ReadDirectCandidatesAsync(task, personId, cancellationToken);
        List<long> required = await ReadRequiredAsync(task, eligible, cancellationToken);
        List<TeamSummary> teams = (await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken))
            .Select(TeamSummary.From)
            .ToList();
        IReadOnlyList<OfferedReviewType> offered = await ReadOfferedAsync(task, personId, cancellationToken);
        IEnumerable<long> defaults = offered.Select(type => type.ReviewerId).OfType<long>();
        List<PersonSummary> named = candidates.Concat(eligible.Where(person => defaults.Contains(person.Id))).DistinctBy(person => person.Id).ToList();
        IReadOnlyList<DeliverableKindView> offeredKinds = (await kinds.ReadOfferedAsync(task, cancellationToken)).Select(DeliverableKindView.From).ToList();
        return new ReviewRequestOptions(named, eligible.Where(person => required.Contains(person.Id)).ToList(), teams, offered, offeredKinds);
    }

    public async Task<IReadOnlyList<PersonSummary>> GetRouteCandidatesAsync(long taskId, long deliverableId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        Deliverable deliverable = RequireDeliverable(state.Work ?? throw new RefusedException(Refusal.NoReview), deliverableId);
        if (deliverable.TeamId is not { } teamId || deliverable.IsOver)
            return [];

        if (!(await rights.GetAsync(session.RequirePersonId(), teamId, cancellationToken)).Has(TeamRight.Dispatch))
            return [];

        return await reviewers.ReadTeamCandidatesAsync(task,
            new TeamRoutingTarget(teamId, deliverable.CurrentRound.AuthorId, deliverable.Reviewers.Select(r => r.PersonId).ToList()),
            cancellationToken);
    }

    public async Task<IReadOnlyList<PersonSummary>> GetHandCandidatesAsync(long taskId, long deliverableId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        Deliverable deliverable = RequireDeliverable(state.Work ?? throw new RefusedException(Refusal.NoReview), deliverableId);
        long callerId = session.RequirePersonId();
        if (deliverable.Reviewers.SingleOrDefault(reviewer => reviewer.PersonId == callerId) is not { } seat || deliverable.IsOver || deliverable.HasAnswered(callerId))
            return [];

        return await reviewers.ReadHandCandidatesAsync(task,
            new HandTarget(callerId, seat.TeamId, deliverable.CurrentRound.AuthorId, deliverable.Reviewers.Select(r => r.PersonId).ToList()),
            cancellationToken);
    }

    private async Task ResubmitPullRequestAsync(MirroredResubmission resubmission, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskReviewState state, Deliverable deliverable, PullRequestRead? read) = resubmission;
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        PullRequestReading? reading = read?.Snapshot is { } snapshot ? await pulls.ReadingOfAsync(snapshot, cancellationToken) : null;
        RoundStart start = new RoundStart(session.RequirePersonId(), clock.GetUtcNow(), task.Project.ShouldCountStaleApprovals, Due: ReviewDue.Again(calendar, deliverable.CurrentRound.DueWorkingDays))
            .MirroredIn(task.Project, reading);
        DeliverableTerms terms = new(deliverable.Name, deliverable.IsOptional, [], [], deliverable.Rule, deliverable.ApprovalsAsked);
        ReviewTransition transition = new ReviewedTask(task, state).Resubmit(new Resubmission(deliverable, terms, start));
        if (read is { Snapshot: null, IsUnanswered: false })
            state.Work!.LoseSight(deliverable);

        await followUp.ApplyAsync(task, transition, cancellationToken);
    }

    /// <summary>
    ///     Asks with a Review type: the next round of the task's deliverable of that type, or a new one with the type's name and verdict
    ///     names, on the review the task has or a new one.
    /// </summary>
    private async Task AskWithTypeAsync(TypedAsking asking, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskReviewState state, RequestApprovalForm form) = asking;
        if (form.Deliverables is not [{ TypeId: { } typeId } asked])
            throw new RefusedException(Refusal.UnknownReviewType);

        TypeOffer offer = await types.RequireOfferedAsync(new TypeChoice(task, typeId, ReviewKind.WorkReview), cancellationToken);
        ReviewType type = offer.Type;
        Deliverable? existing = state.Work?.Deliverables.LastOrDefault(deliverable => deliverable.TypeId == typeId);
        long authorId = session.RequirePersonId();
        if (existing is not null)
            state.Work!.CheckAskAgain(existing, new ReviewViewer(authorId, CanChange: true, task.IsClosed)).ThrowIfDenied();

        IReadOnlyDictionary<DeliverableForm, DeliverableKind> kindOf = await RequireKindsAsync(task, existing is null ? [asked] : [], cancellationToken);
        if (existing is not null)
            RequireLinkFits(existing, asked.Link);

        List<long> required = await ReadRequiredAsync(task, await reviewers.ReadEligibleAsync(task, cancellationToken), cancellationToken);
        DeliverableTerms terms = TermsOf(asked, new Seating(required, authorId)) with { Name = existing?.Name ?? type.Name, IsTyped = true };
        RequireOptionalLetsNothingGo(new OptionalAsking(state.Work, existing, terms));
        HashSet<long> kept = existing?.Reviewers.Select(reviewer => reviewer.PersonId).ToHashSet() ?? [];
        kept.Add(offer.PersonBeforeId);

        await RequireReviewersAsync(task, new ReviewerSelection(asked.ReviewerIds, asked.TeamId is { } team ? [team] : [], authorId, kept), cancellationToken);

        DateTimeOffset now = clock.GetUtcNow();
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        ReviewedTask reviewed = new(task, state);
        ReviewTransition transition;
        ReviewDue due = asked.DueDate is null ? DefaultDueOf(new TypedRound(type, existing), calendar) : DueOf(asked, calendar);
        RoundStart start = new(authorId, now, task.Project.ShouldCountStaleApprovals, Due: due);
        Deliverable deliverable = existing ?? new Deliverable { TypeId = type.Id, TypeName = type.Name, Verdicts = type.Verdicts with { }, KindId = kindOf.GetValueOrDefault(asked)?.Id };
        if (existing is not null)
            transition = reviewed.Resubmit(new Resubmission(existing, terms, start));
        else
        {
            deliverable.Apply(terms);
            if (state.Work is not null)
                transition = reviewed.AddWork(deliverable, start);
            else
            {
                Require([terms]);
                WorkReview added = AddReview(task);
                added.Add(deliverable, start);
                transition = reviewed.RequestWork(added, now);
            }
        }

        await followUp.ApplyAsync(task, transition, cancellationToken);
        await TellAskedAsync(task, [terms], cancellationToken);
    }

    /// <summary>Refuses an optional deliverable asked with a type where it would leave the review with less to hold it up than a change may.</summary>
    private static void RequireOptionalLetsNothingGo(OptionalAsking asking)
    {
        (WorkReview? review, Deliverable? existing, DeliverableTerms terms) = asking;
        if (review is null || !terms.IsOptional)
            return;

        if (existing is { CanBecomeOptional: false })
            throw new RefusedException(Refusal.DeliverableSentBack);

        if (!VerdictRule.HasRequired(review.Deliverables.Where(deliverable => deliverable != existing).Select(deliverable => deliverable.IsOptional)))
            throw new RefusedException(Refusal.NoRequiredDeliverable);
    }

    private async Task TellAskedAsync(TaskItem task, IReadOnlyList<DeliverableTerms> asked, CancellationToken cancellationToken)
    {
        await notices.ProduceReviewRequestedAsync(task, asked.SelectMany(terms => terms.ReviewerIds).Distinct().ToList(), cancellationToken);
        foreach (long teamId in asked.Select(terms => terms.TeamId).OfType<long>().Distinct())
            await notices.ProduceTeamReviewRequestedAsync(task, teamId, cancellationToken);
    }

    private WorkReview AddReview(TaskItem task)
    {
        WorkReview added = new() { TaskId = task.Id };
        db.WorkReviews.Add(added);
        return added;
    }

    private async Task<IReadOnlyList<OfferedReviewType>> ReadOfferedAsync(TaskItem task, long authorId, CancellationToken cancellationToken)
    {
        IReadOnlyList<TypeOffer> offers = await types.ReadOfferedAsync(task, cancellationToken);
        if (offers.Count == 0)
            return [];

        WorkReview? review = await reviews.FindAsync(task.Id, cancellationToken);
        HashSet<long> eligible = (await reviewers.ReadEligibleAsync(task, cancellationToken)).Select(person => person.Id).ToHashSet();
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return offers.Select(offer =>
        {
            ReviewType type = offer.Type;
            bool isShared = offers.Count(other => string.Equals(other.Type.Name, type.Name, StringComparison.CurrentCultureIgnoreCase)) > 1;
            bool isPersonAsked = type.DefaultReviewer == DefaultReviewer.PersonBefore;
            bool isAskable = offer.PersonBeforeId != authorId && eligible.Contains(offer.PersonBeforeId);
            Deliverable? asked = review?.Deliverables.LastOrDefault(deliverable => deliverable.TypeId == type.Id);
            return OfferedReviewType.From(type, new OfferedDefaults(
                isShared ? type.Team.Name : null,
                isPersonAsked && isAskable ? offer.PersonBeforeId : null,
                isPersonAsked ? null : offer.SourceTeamId,
                DefaultDueOf(new TypedRound(type, asked), calendar).Date,
                review?.Deliverables.Any(deliverable => deliverable.TypeId == type.Id && deliverable.IsPending) ?? false));
        }).ToList();
    }

    /// <summary>The pull requests the forms name, as GitHub tells them, for a caller who may change the task.</summary>
    private async Task<IReadOnlyDictionary<DeliverableForm, LinkedPullRequest>> ReadLinksAsync(long taskId, IReadOnlyList<DeliverableForm> forms, CancellationToken cancellationToken)
    {
        Dictionary<DeliverableForm, LinkedPullRequest> linked = new();
        if (forms.Count == 0)
            return linked;

        await RequireChangeAsync(taskId, cancellationToken);
        foreach (DeliverableForm form in forms)
            linked[form] = await pulls.ReadForLinkAsync(form.PullRequestUrl, cancellationToken);

        return linked;
    }

    /// <summary>What GitHub says of the pull request a new round is asked about; null when the deliverable is no pull request.</summary>
    private async Task<PullRequestRead?> ReadLinkedAsync(ResubmitForm form, CancellationToken cancellationToken)
    {
        PullRequest? pull = await db.PullRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.DeliverableId == form.DeliverableId && item.Deliverable.Review.TaskId == form.TaskId, cancellationToken);
        if (pull is null)
            return null;

        await RequireChangeAsync(form.TaskId, cancellationToken);
        return await pulls.ReadAsync(pull, cancellationToken);
    }

    private async Task RequireChangeAsync(long taskId, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!await tasks.CanChangeAsync(task, cancellationToken))
            throw new RefusedException(Refusal.ProjectChangeNotAllowed);
    }

    /// <summary>Makes a new deliverable the linked pull request, and its first round one GitHub decides.</summary>
    private async Task<RoundStart> LinkAsync(Deliverable deliverable, Linking linking, CancellationToken cancellationToken)
    {
        (LinkedPullRequest link, TaskItem task, RoundStart start) = linking;
        deliverable.PullRequest = new PullRequest { Owner = link.Address.Owner, Repository = link.Address.Repository, Number = link.Address.Number, Url = link.Url };
        return start.MirroredIn(task.Project, await pulls.ReadingOfAsync(link.Snapshot, cancellationToken));
    }

    private static DeliverableTerms PullRequestTermsOf(DeliverableForm form, string defaultName)
    {
        int approvals = form.ApprovalsAsked ?? Deliverable.DEFAULT_GITHUB_APPROVALS;
        if (approvals < 1)
            throw new RefusedException(Refusal.InvalidApprovalCount);

        string name = form.Name.Trim();
        return new DeliverableTerms(name.Length == 0 ? defaultName : name, form.IsOptional, [], [], ApprovalRule.AtLeast, approvals);
    }

    /// <summary>What a pull request its Author names nothing is called: nothing when it is the only deliverable asked.</summary>
    private static string DefaultNameOf(RequestApprovalForm form, PullRequestAddress address) => form.Deliverables.Count > 1 ? NameOf(address) : string.Empty;

    private static string NameOf(PullRequestAddress address)
    {
        string name = $"{address.Repository}#{address.Number.ToInvariantString()}";
        return name.Length > Deliverable.MAX_NAME_LENGTH ? name[^Deliverable.MAX_NAME_LENGTH..] : name;
    }

    private static bool IsNamingReviewers(DeliverableForm form) => form.ReviewerIds.Count > 0 || form.TeamId is not null;

    private static ReviewDue DueOf(DeliverableForm form, WorkingCalendar calendar) =>
        form.DueDate is { } date ? ReviewDue.On(calendar, (calendar.Now, date)) : ReviewDue.In(calendar, ReviewDue.DEFAULT_WORKING_DAYS);

    /// <summary>The due date a typed round gets unless one is named: as many working days as the round before, or as its type says.</summary>
    private static ReviewDue DefaultDueOf(TypedRound round, WorkingCalendar calendar) =>
        round.Asked is null ? ReviewDue.In(calendar, round.Type.DueWorkingDays) : ReviewDue.Again(calendar, round.Asked.CurrentRound.DueWorkingDays);

    private static List<long> NamedIn(RequestApprovalForm form) => form.Deliverables.SelectMany(deliverable => deliverable.ReviewerIds).Distinct().ToList();

    private static List<long> TeamsIn(RequestApprovalForm form) => form.Deliverables.Select(deliverable => deliverable.TeamId).OfType<long>().Distinct().ToList();

    private static HashSet<(long Deliverable, long Person)> SeatsOf(WorkReview review) =>
        review.Deliverables.SelectMany(deliverable => deliverable.Reviewers.Select(reviewer => (deliverable.Id, reviewer.PersonId))).ToHashSet();

    private static HashSet<(long Deliverable, long Team)> TeamSeatsOf(WorkReview review) =>
        review.Deliverables.Where(deliverable => deliverable.TeamId is not null).Select(deliverable => (deliverable.Id, deliverable.TeamId!.Value)).ToHashSet();

    /// <summary>What the form asks of a deliverable seated as <paramref name="seating" /> says, with the required reviewers added to one that is not optional.</summary>
    private static DeliverableTerms TermsOf(DeliverableForm form, Seating seating)
    {
        List<long> asked = form.IsOptional ? [] : seating.RequiredIds.Where(id => id != seating.AuthorId).ToList();
        List<long> reviewers = form.ReviewerIds.Concat(asked.Except(form.ReviewerIds)).ToList();
        if (VerdictRule.Check(new ReviewRequest(seating.AuthorId, reviewers, form.Rule, form.ApprovalsAsked, form.TeamId)) is { } denial)
            throw new RefusedException(RefusalOf(denial));

        return new DeliverableTerms(form.Name.Trim(), form.IsOptional, reviewers, asked, form.Rule, form.ApprovalsAsked, form.TeamId, Link: form.Link.Trim());
    }

    /// <summary>The kinds the forms ask their new deliverables as, each one the task offers and carrying what its form gives.</summary>
    private async Task<IReadOnlyDictionary<DeliverableForm, DeliverableKind>> RequireKindsAsync(TaskItem task, IEnumerable<DeliverableForm> forms, CancellationToken cancellationToken)
    {
        Dictionary<DeliverableForm, DeliverableKind> asked = new();
        foreach (DeliverableForm form in forms)
        {
            if (form.KindId is not { } kindId)
            {
                if (!string.IsNullOrWhiteSpace(form.Link) || !string.IsNullOrWhiteSpace(form.PullRequestUrl))
                    throw new RefusedException(Refusal.DeliverableKindCarriesOther);

                continue;
            }

            DeliverableKind kind = await kinds.RequireOfferedAsync(task, kindId, cancellationToken);
            if (kind.Carries == DeliverableCarries.PullRequest && form.TypeId is not null)
                throw new RefusedException(Refusal.DeliverableKindCarriesOther);

            if (kind.Check(form.Link, form.PullRequestUrl) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            asked[form] = kind;
        }

        return asked;
    }

    /// <summary>Refuses a link that the kind of a deliverable already asked does not take: one on a deliverable that carries none, or one off its host.</summary>
    private static void RequireLinkFits(Deliverable deliverable, string link)
    {
        if (deliverable.Kind is { Carries: DeliverableCarries.Link } kind)
        {
            if (kind.Check(link, string.Empty) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            return;
        }

        if (!string.IsNullOrWhiteSpace(link))
            throw new RefusedException(Refusal.DeliverableKindCarriesOther);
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

    private static Refusal RefusalOf(KindDenial denial) => denial switch
    {
        KindDenial.MissingLink => Refusal.MissingDeliverableLink,
        KindDenial.NotAWebAddress => Refusal.InvalidDeliverableLink,
        KindDenial.OtherHost => Refusal.DeliverableLinkWrongHost,
        KindDenial.MissingPullRequest => Refusal.InvalidPullRequestAddress,
        KindDenial.CarriesOther => Refusal.DeliverableKindCarriesOther,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    private static Refusal RefusalOf(VerdictDenial denial) => denial switch
    {
        VerdictDenial.NotAReviewer => Refusal.NotAReviewer,
        VerdictDenial.RoundOver => Refusal.ReviewRoundOver,
        VerdictDenial.AlreadyAnswered => Refusal.VerdictAlreadyGiven,
        VerdictDenial.AttachmentsChanged => Refusal.ReviewAttachmentsChanged,
        VerdictDenial.RequiredReviewerCannotDecline => Refusal.RequiredReviewerCannotDecline,
        VerdictDenial.AlreadyReviewer => Refusal.AlreadyReviewer,
        VerdictDenial.AuthorCannotReview => Refusal.AuthorCannotReview,
        VerdictDenial.RejectNotOffered => Refusal.RejectNotOffered,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    /// <summary>Refuses unless every named reviewer and team is active, eligible and allowed for the caller.</summary>
    private async Task RequireReviewersAsync(TaskItem task, ReviewerSelection selection, CancellationToken cancellationToken)
    {
        if (selection.TeamIds.Count > 0 && await db.Teams.CountAsync(team => selection.TeamIds.Contains(team.Id), cancellationToken) != selection.TeamIds.Count)
            throw new RefusedException(Refusal.UnknownTeam);

        if (selection.ReviewerIds.Count == 0)
            return;

        if (await db.People.CountAsync(person => selection.ReviewerIds.Contains(person.Id) && person.DeactivatedAt == null, cancellationToken) != selection.ReviewerIds.Count)
            throw new RefusedException(Refusal.UnknownPerson);

        IReadOnlyList<PersonSummary> eligible = await reviewers.ReadEligibleAsync(task, cancellationToken);
        if (selection.ReviewerIds.Any(id => eligible.All(person => person.Id != id)))
            throw new RefusedException(Refusal.GuestCannotReview);

        IReadOnlyList<PersonSummary> direct = await reviewers.ReadDirectCandidatesAsync(task, selection.AuthorId, cancellationToken);
        if (selection.ReviewerIds.Any(id => !selection.KeptIds.Contains(id) && direct.All(person => person.Id != id)))
            throw new RefusedException(Refusal.ReviewReviewerNotAllowed);
    }

    /// <summary>The ids of the people among <paramref name="eligible" /> the owning project of <paramref name="task" /> requires.</summary>
    private async Task<List<long>> ReadRequiredAsync(TaskItem task, IReadOnlyList<PersonSummary> eligible, CancellationToken cancellationToken)
    {
        List<long> required = await db.ProjectRequiredReviewers
            .Where(rule => rule.ProjectId == task.ProjectId)
            .Select(rule => rule.PersonId)
            .ToListAsync(cancellationToken);
        return required.Where(id => eligible.Any(person => person.Id == id)).ToList();
    }

    /// <summary>A pull request about to be linked to a deliverable of a task, and its first round.</summary>
    private readonly record struct Linking(LinkedPullRequest Link, TaskItem Task, RoundStart Start);

    /// <summary>A new round of a pull request, with what GitHub says of it now.</summary>
    private readonly record struct MirroredResubmission(TaskItem Task, TaskReviewState Reviews, Deliverable Deliverable, PullRequestRead? Read);

    /// <summary>Terms asked with a type, on a deliverable the review has or a new one.</summary>
    private readonly record struct OptionalAsking(WorkReview? Review, Deliverable? Existing, DeliverableTerms Terms);

    private readonly record struct ReviewerSelection(IReadOnlyList<long> ReviewerIds, IReadOnlyList<long> TeamIds, long AuthorId, IReadOnlySet<long> KeptIds);

    /// <summary>Who a project requires on a deliverable, and who asks for its current round.</summary>
    private readonly record struct Seating(IReadOnlyList<long> RequiredIds, long AuthorId);

    /// <summary>A request asked with a Review type, for a task and its reviews.</summary>
    private readonly record struct TypedAsking(TaskItem Task, TaskReviewState Reviews, RequestApprovalForm Form);

    /// <summary>A round asked with a type, of the deliverable already asked with it if the review has one.</summary>
    private readonly record struct TypedRound(ReviewType Type, Deliverable? Asked);
}
