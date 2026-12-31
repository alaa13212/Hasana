using Hasana.Application.Calendar;
using Hasana.Application.Extensions;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Attachments;
using Hasana.Domain.Calendar;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Reviews;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Tasks;
using Hasana.Infrastructure.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class ReviewService(HasanaDbContext db, IWorkChanges changes, ITaskAccess tasks, ITaskReviews reviews, ITaskReviewers reviewers, ITeamRights rights, IReviewTypes types, IDeliverableKinds kinds, IReviewFollowUp followUp, IExpectedAsks expected, INoticeProducer notices, IWorkingCalendarService calendars, IPullRequests pulls, ITaskReaders readers, IDraftClearing drafts, IMentionFollowing following, IMarkdownText markdown, ICurrentSession session, ISharedReads reads, TimeProvider clock) : IReviewService
{
    public async Task RequestApprovalAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.Deliverables.Any(deliverable => deliverable.TypeId is not null))
        {
            await AskWithTypeAsync(form, cancellationToken);
            return;
        }

        int linking = form.Deliverables.Count(deliverable => deliverable.IsPullRequest);
        IReadOnlyDictionary<PullRequestAddress, PullRequestSnapshot> read = await ReadLinksAsync(new LinkAsking(form.TaskId, linking), async task =>
            (await CheckRequestAsync(new Asking(task, await RequireOpenStateAsync(task, cancellationToken), form), cancellationToken)).Links, cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            Asking asking = new(task, await RequireOpenStateAsync(task, cancellationToken), form);
            CheckedRequest request = await CheckRequestAsync(asking, cancellationToken);
            long authorId = session.RequirePersonId();
            DateTimeOffset now = clock.GetUtcNow();
            WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
            List<Resubmission> asked = new();
            foreach ((AskedDeliverable next, DeliverableTerms terms) in request.Asked)
            {
                DeliverableForm deliverableForm = next.Form;
                Deliverable deliverable = next.Item?.Deliverable ?? new Deliverable();
                deliverable.KindId = next.KindId;
                RoundStart start = new(authorId, now, task.Project.ShouldCountStaleApprovals, Due: DueOf(deliverableForm, calendar)) { IsByAgent = session.IsAgent, Note = form.Note.Trim() };
                if (request.Links.TryGetValue(deliverableForm, out PullRequestLink? link))
                    start = await LinkAsync(deliverable, new Linking(link, read[link.Address], task, start), cancellationToken);

                else
                    deliverable.PullRequest = null;

                asked.Add(new Resubmission(deliverable, terms, start));
            }

            List<(ExpectedDeliverable Item, Deliverable Deliverable)> begun = request.Asked.Zip(asked).Where(pair => pair.First.Asked.Item is not null).Select(pair => (pair.First.Asked.Item!, pair.Second.Deliverable)).ToList();
            foreach ((ExpectedDeliverable item, Deliverable deliverable) in begun)
                item.Ask(deliverable);

            ReviewTransition transition = asking.Reviews.Work is null
                ? new ReviewedTask(task, asking.Reviews).RequestWork(AddReview(task, asked), now)
                : new ReviewedTask(task, asking.Reviews).AskWork(asked, now);
            List<Deliverable> created = asked.Select(resubmission => resubmission.Deliverable).ToList();
            await AttachAsync(task, created.Zip(form.Deliverables).ToList(), cancellationToken);
            await expected.BeginAsync(task, begun, cancellationToken);
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await TellAskedAsync(task, created, cancellationToken);
        }, cancellationToken);
    }

    public async Task ChangeRequestAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        int linkCount = form.Deliverables.Count(deliverable => deliverable is { Id: null, IsPullRequest: true });
        IReadOnlyDictionary<PullRequestAddress, PullRequestSnapshot> read = await ReadLinksAsync(new LinkAsking(form.TaskId, linkCount), async task =>
            (await CheckChangeAsync(new Asking(task, await reviews.FindStateAsync(task, cancellationToken), form), cancellationToken)).Links, cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            CheckedChange change = await CheckChangeAsync(new Asking(task, state, form), cancellationToken);
            WorkReview review = change.Review;
            long personId = session.RequirePersonId();
            HashSet<(long Deliverable, long Person)> before = SeatsOf(review);
            HashSet<(long Deliverable, long Team)> beforeTeams = TeamSeatsOf(review);
            WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
            DateTimeOffset now = clock.GetUtcNow();
            bool isWithdrawn = review is { IsWithdrawn: true, IsHeldBack: false };
            Dictionary<DeliverableForm, RoundStart> linking = new();
            Dictionary<DeliverableForm, Deliverable> additions = new();
            foreach ((_, DeliverableTerms terms, DeliverableForm deliverableForm) in change.Asked.Where(pair => pair.Existing is null))
            {
                Deliverable added = new() { KindId = change.KindOf.GetValueOrDefault(deliverableForm)?.Id };
                added.Apply(terms);
                RoundStart start = new(personId, now, task.Project.ShouldCountStaleApprovals, isWithdrawn, DueOf(deliverableForm, calendar)) { IsByAgent = session.IsAgent };
                if (change.Links.TryGetValue(deliverableForm, out PullRequestLink? link))
                    start = await LinkAsync(added, new Linking(link, read[link.Address], task, start), cancellationToken);

                additions[deliverableForm] = added;
                linking[deliverableForm] = start;
            }

            ReviewTransition transition = new ReviewedTask(task, state).ChangeWork(() =>
            {
                foreach (Deliverable deliverable in change.Removed)
                    review.Remove(deliverable);

                foreach ((Deliverable? existing, DeliverableTerms terms, DeliverableForm deliverableForm) in change.Asked)
                {
                    if (existing is not null)
                    {
                        RequireDueAhead(deliverableForm, new EarliestDue(calendar.Today, existing.CurrentRound.DueDate));
                        review.Change(existing, terms);
                        if (change.Taken.Contains(existing))
                            review.Submit(existing, new RoundStart(personId, now, task.Project.ShouldCountStaleApprovals, Due: ReviewDue.Again(calendar, existing.CurrentRound.DueWorkingDays)) { IsByAgent = session.IsAgent });

                        ReviewRound round = existing.CurrentRound;
                        if (deliverableForm.DueDate is { } date && date != round.DueDate)
                            round.SetDue(ReviewDue.On(calendar, (round.DueStartedAt, date)));

                        continue;
                    }

                    review.Add(additions[deliverableForm], linking[deliverableForm]);
                }
            }, now);
            await AttachAsync(task, additions.Select(addition => (addition.Value, addition.Key)).ToList(), cancellationToken);
            await followUp.ApplyAsync(task, transition, cancellationToken);

            await changes.SaveSoFarAsync(cancellationToken);
            await pulls.RequestRefreshAfterChangeAsync(task.Id, review.Deliverables.Where(deliverable => deliverable.IsMirrored).Select(deliverable => deliverable.PullRequest!).ToList(), cancellationToken);

            List<ReviewAsk> newAsks = review.Deliverables.Where(deliverable => !deliverable.IsOver)
                .Select(deliverable => new ReviewAsk(deliverable.CurrentRound,
                    deliverable.Reviewers.Where(reviewer => !before.Contains((deliverable.Id, reviewer.PersonId))).Select(reviewer => reviewer.PersonId).ToList()))
                .Where(ask => ask.ReviewerIds.Count > 0)
                .ToList();
            await notices.ProduceReviewRequestedAsync(task, newAsks, cancellationToken);
            foreach (IGrouping<long, Deliverable> teamGroup in review.Deliverables
                         .Where(deliverable => !deliverable.IsOver && deliverable.TeamId is { } id && !beforeTeams.Contains((deliverable.Id, id)))
                         .GroupBy(deliverable => deliverable.TeamId!.Value))
                await notices.ProduceTeamReviewRequestedAsync(task, new TeamReviewAsk(teamGroup.Key, teamGroup.Select(deliverable => deliverable.CurrentRound).ToList()), cancellationToken);
        }, cancellationToken);
    }

    public Task CancelRequestAsync(long taskId, CancellationToken cancellationToken) => changes.ChangeTaskAsync(taskId, async task =>
    {
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
        review.CheckCancel(new ReviewViewer(session.RequirePersonId(), CanChange: true, task.IsClosed))?.ToRefusal().Throw();

        ReviewTransition transition = new ReviewedTask(task, state).CancelWork(clock.GetUtcNow());
        await followUp.ApplyAsync(task, transition, cancellationToken);
    }, cancellationToken);

    public async Task ResubmitAsync(ResubmitForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        PullRequestRead? read = await ReadLinkedAsync(form, cancellationToken);
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            Deliverable deliverable = RequireResubmittable(new ReviewedTask(task, state), form);
            RoundSeats seats = await SeatsAgainAsync(new ReviewedTask(task, state), deliverable, cancellationToken);
            await db.RequireTeamsInUseAsync(seats.AllTeamIds, cancellationToken);
            long authorId = session.RequirePersonId();
            if (deliverable.IsMirrored)
            {
                ReviewDue dueAgain = ReviewDue.Again(await calendars.ReadCalendarAsync(clock, cancellationToken), deliverable.CurrentRound.DueWorkingDays);
                RoundStart next = new(authorId, clock.GetUtcNow(), task.Project.ShouldCountStaleApprovals, Due: dueAgain) { IsByAgent = session.IsAgent, Note = form.Note.Trim() };
                DeliverableTerms standing = new(deliverable.Name, deliverable.IsOptional, [], [], deliverable.Rule, deliverable.ApprovalsAsked);
                ReviewTransition mirrored = await ResubmitPullRequestAsync(new MirroredResubmission(new ReviewedTask(task, state), new Resubmission(deliverable, standing, next), read), cancellationToken);
                await followUp.ApplyAsync(task, mirrored, cancellationToken);
                return;
            }

            new OwnWork(task, state.ExpectedAs(deliverable)).RequireOthers(seats.PersonIds);
            if (seats.PersonIds.Contains(authorId))
                throw new RefusedException(Refusal.AuthorCannotReview);

            await HoldAskedAsync(task, seats.PersonIds, cancellationToken);
            IReadOnlyList<PersonSummary> eligible = await reviewers.ReadEligibleAsync(task, cancellationToken);
            IReadOnlyList<long> required = deliverable.IsOptional || deliverable.PullRequest is not null
                ? []
                : (await reviewers.ReadRequirementAsync(task, cancellationToken)).SeatsOn(deliverable, new OwnWork(task, state.ExpectedAs(deliverable)).OwnersWith(authorId));
            List<long> still = seats.PersonIds.Where(id => eligible.Any(person => person.Id == id)).Union(required).ToList();
            int askedCount = still.Count + (seats.TeamId is null ? 0 : 1);
            if (askedCount == 0)
            {
                await reviewers.RequireAbleAsync(AskedPeople.On(task, seats.PersonIds), cancellationToken);
                throw new RefusedException(Refusal.MissingReviewer);
            }

            int? approvalsAsked = deliverable.Rule == ApprovalRule.AtLeast && deliverable.ApprovalsAsked is { } asked ? Math.Min(asked, askedCount) : deliverable.ApprovalsAsked;
            ReviewDue due = ReviewDue.Again(await calendars.ReadCalendarAsync(clock, cancellationToken), deliverable.CurrentRound.DueWorkingDays);
            ReviewTransition transition = new ReviewedTask(task, state).Resubmit(new Resubmission(
                deliverable,
                new DeliverableTerms(deliverable.Name, deliverable.IsOptional, still, required, deliverable.Rule, approvalsAsked, seats.TeamId, Link: form.Link?.Trim()),
                new RoundStart(authorId, clock.GetUtcNow(), task.Project.ShouldCountStaleApprovals, Due: due) { IsByAgent = session.IsAgent, Note = form.Note.Trim() }));
            await followUp.ApplyAsync(task, transition, cancellationToken);

            await notices.ProduceReviewRequestedAsync(task, [new ReviewAsk(deliverable.CurrentRound, deliverable.WaitingOn.ToList())], cancellationToken);
            await TellTeamsAskedAsync(task, [deliverable], cancellationToken);
        }, cancellationToken);
    }

    public async Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText words = TextLimit.OF_VERDICT_COMMENT.Store(form.Comment, markdown, cancellationToken);
        MentioningTask mentioning = new(form.TaskId, words.Value.Mentions(cancellationToken));
        await changes.ChangeTaskAsReaderAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
            WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
            Deliverable deliverable = RequireDeliverable(review, form.DeliverableId);
            long personId = session.RequirePersonId();
            if (deliverable.Check(new VerdictAttempt(personId, form.Verdict, form.Round, form.Revision) { IsByAgent = session.IsAgent, IsChange = form.IsChange }) is { } denial)
                throw new RefusedException(RefusalOf(denial));

            await db.HoldPersonSharedAsync(personId, cancellationToken);
            if (await reviewers.FindBarAsync(task, personId, cancellationToken) is { } bar)
                throw new RefusedException(bar == ReviewerBar.Guest ? Refusal.GuestCannotReview : Refusal.PersonDeactivated);

            ReviewVerdict verdict = new() { ReviewerId = personId, IsByAgent = session.IsAgent, Kind = form.Verdict, Comment = words.Value, At = clock.GetUtcNow() };
            ReviewedTask reviewed = new(task, state);
            ReviewTransition transition = form.IsChange
                ? reviewed.ChangeVerdict(new VerdictChange(deliverable, verdict, await calendars.ReadCalendarAsync(clock, cancellationToken)))
                : reviewed.GiveVerdict(deliverable, verdict);
            bool isRejection = verdict.Kind == Verdict.Reject && transition.Status == WorkStatus.ReviewRejected && transition.PreviousStatus != WorkStatus.ReviewRejected
                               && task.RequesterId != task.AssigneeId;
            await following.FollowMentionedPeopleAsync([mentioning], cancellationToken);
            await notices.ProduceVerdictAsync(task, new VerdictGiven(verdict, mentioning.Mentions)
            {
                ToldBeforeIds = form.IsChange ? await ReadToldBeforeAsync(new VerdictReplaced(task, transition, deliverable.CurrentRound.ReplacedOf(personId)), cancellationToken) : [],
                RejectedForId = isRejection ? task.RequesterId : null,
            }, cancellationToken);
            await drafts.ClearAsync(DraftPlace.OfVerdict(deliverable.Id), cancellationToken);
            await followUp.ApplyAsync(task, transition, cancellationToken);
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
            deliverable.CheckRoute(new ReviewViewer(callerId, CanChange: false, task.IsClosed, canRoute), targetId)?.ToRefusal().Throw();

            string teamName = await reviewers.PrepareRoutingAsync(task,
                new RoutingValidation(deliverable.TeamId!.Value, deliverable.CurrentRound.AuthorId, targetId, deliverable.Reviewers.Select(r => r.PersonId).ToList()),
                cancellationToken);
            ReviewTransition transition = new ReviewedTask(task, state).RouteWork(deliverable, new ReviewRouting(targetId, teamName, clock.GetUtcNow()));
            deliverable.CurrentRound.StartDueOver(await calendars.ReadCalendarAsync(clock, cancellationToken));
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await notices.ProduceReviewRequestedAsync(task, [new ReviewAsk(deliverable.CurrentRound, [targetId])], cancellationToken);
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

            await reviewers.RequireAbleAsync(AskedPeople.On(task, [targetId]), cancellationToken);
            ReviewReviewer seat = deliverable.Reviewers.Single(reviewer => reviewer.PersonId == callerId);
            IReadOnlyList<PersonSummary> candidates = await reviewers.ReadHandCandidatesAsync(task,
                new HandTarget(callerId, seat.TeamId, deliverable.CurrentRound.AuthorId, deliverable.Reviewers.Select(r => r.PersonId).ToList()),
                cancellationToken);
            if (candidates.All(person => person.Id != targetId))
                throw new RefusedException(Refusal.ReviewReviewerNotAllowed);

            IReadOnlyList<long> required = (await reviewers.ReadRequirementAsync(task, cancellationToken)).RequiredIds;
            ReviewTransition transition = new ReviewedTask(task, state).HandWork(deliverable, new ReviewHandOff(callerId, targetId, clock.GetUtcNow()) { RequiredIds = required });
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await notices.ProduceReviewHandedAsync(task, new ReviewHandOffNotice(deliverable.CurrentRound, targetId), cancellationToken);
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
            await notices.ProduceReviewDeclinedAsync(task, deliverable.CurrentRound, cancellationToken);
        }, cancellationToken);
    }

    public Task<ReviewRequestOptions> GetRequestOptionsAsync(long taskId, CancellationToken cancellationToken) => reads.ReadTogetherAsync(async () =>
    {
        TaskItem task = await tasks.RequireReadAsync(taskId, cancellationToken);
        if (!await tasks.CanChangeAsync(task, cancellationToken))
            return ReviewRequestOptions.None;

        long personId = session.RequirePersonId();
        IReadOnlyList<PersonSummary> eligible = await reviewers.ReadEligibleAsync(task, cancellationToken);
        IReadOnlyList<PersonSummary> candidates = await reviewers.ReadDirectCandidatesAsync(task, personId, cancellationToken);
        ReviewRequirement requirement = await reviewers.ReadRequirementAsync(task, cancellationToken);
        List<TeamSummary> teams = (await db.ReadTeamsInUseAsync(cancellationToken)).Select(TeamSummary.From).ToList();
        KindOffering offeredKinds = await kinds.ReadOfferedAsync(task, cancellationToken);
        IReadOnlyList<OfferedReviewType> offered = await ReadOfferedAsync(task, offeredKinds, cancellationToken);
        IEnumerable<long> defaults = offered.Select(type => type.ReviewerId).OfType<long>();
        List<PersonSummary> named = candidates.Concat(eligible.Where(person => defaults.Contains(person.Id))).DistinctBy(person => person.Id).ToList();
        List<PersonSummary> required = eligible.Where(person => requirement.RequiredIds.Contains(person.Id)).ToList();
        List<ExpectedDeliverable> approved = await db.ExpectedDeliverables.AsNoTracking().Where(item => item.TaskId == taskId && item.ApproverKind != null).ToListAsync(cancellationToken);
        List<long> approverIds = (await expected.FindApproversAsync(task, approved, cancellationToken)).Values.Select(approver => approver.Who.PersonId).OfType<long>().Where(id => id != personId).ToList();
        List<PersonSummary> approvers = eligible.Where(person => approverIds.Contains(person.Id)).ToList();
        IReadOnlySet<long> outsiders = await readers.FindOutsidersAsync(named.Concat(approvers).Concat(required).Select(person => person.Id).Distinct().ToArray(), taskId, cancellationToken);
        AskableReviewers askable = new(named, required, teams, offered)
        {
            SuggestedId = await reviewers.FindSuggestedAsync(task, new ReviewAsking(personId, candidates.Where(person => !outsiders.Contains(person.Id)).ToList()), cancellationToken),
            OutsiderIds = outsiders.ToList(),
            Approvers = approvers,
            UnableRequired = await ReadUnableAsync(requirement, personId, cancellationToken),
            StandIns = await ReadStandInsAsync(task, requirement, cancellationToken),
        };
        return ReviewRequestOptions.From(askable, offeredKinds.Offered.Select(DeliverableKindView.From).ToList());
    });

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

    /// <summary>The ids of those told of a verdict replaced, and of the Requester told that it completed a task the change opens again, who may still read the task.</summary>
    private async Task<IReadOnlyList<long>> ReadToldBeforeAsync(VerdictReplaced change, CancellationToken cancellationToken)
    {
        (TaskItem task, ReviewTransition transition, IReadOnlyList<ReviewVerdict> replaced) = change;
        long[] requester = transition.PreviousStatus.IsReached() && !transition.Status.IsClosed() && task.RequesterId is { } requesterId ? [requesterId] : [];
        long[] verdictIds = replaced.Select(verdict => verdict.Id).ToArray();
        long[] toldIds = await db.InboxItems.Where(item => verdictIds.Contains(item.VerdictId!.Value)).Select(item => item.RecipientId).Distinct().ToArrayAsync(cancellationToken);
        toldIds = [.. toldIds.Union(requester)];
        return toldIds.Except(await readers.FindOutsidersAsync(toldIds, task.Id, cancellationToken)).ToList();
    }

    /// <summary>Submits the next round of a pull request that GitHub decides, by what it says now.</summary>
    private async Task<ReviewTransition> ResubmitPullRequestAsync(MirroredResubmission resubmission, CancellationToken cancellationToken)
    {
        (ReviewedTask reviewed, Resubmission asked, PullRequestRead? read) = resubmission;
        PullRequestReading? reading = read?.Snapshot is { } snapshot ? await pulls.ReadingOfAsync(snapshot, cancellationToken) : null;
        ReviewTransition transition = reviewed.Resubmit(asked with { Start = asked.Start.MirroredIn(reviewed.Task.Project, reading) });
        if (read is { Snapshot: null, IsUnanswered: false })
            reviewed.Reviews.Work!.LoseSight(asked.Deliverable);

        return transition;
    }

    /// <summary>
    ///     Asks with a Review type: the next round of the task's deliverable of that type, or a new one with the type's name, and its verdict
    ///     names unless it is a pull request, on the review the task has or a new one.
    /// </summary>
    private async Task AskWithTypeAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        TypedRead read = form.Deliverables.Exists(deliverable => deliverable.IsPullRequest) ? await ReadTypedAsync(form, cancellationToken) : default;
        await changes.ChangeTaskAsync(form.TaskId, async task =>
        {
            TaskReviewState state = await RequireOpenStateAsync(task, cancellationToken);
            CheckedTyped typed = await CheckTypedAsync(new Asking(task, state, form), cancellationToken);
            (DeliverableForm asked, ReviewType type, Deliverable? existing, DeliverableTerms terms) = typed;
            DateTimeOffset now = clock.GetUtcNow();
            WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
            ReviewDue due = asked.DueDate is null ? DefaultDueOf(new TypedRound(type, existing), calendar) : DueOf(asked, calendar);
            RoundStart start = new(session.RequirePersonId(), now, task.Project.ShouldCountStaleApprovals, Due: due) { IsByAgent = session.IsAgent, Note = form.Note.Trim() };
            ReviewedTask reviewed = new(task, state);
            ReviewTransition transition;
            Deliverable deliverable = existing ?? new Deliverable { TypeId = type.Id, TypeName = type.Name, Verdicts = typed.Link is null ? type.Verdicts with { } : VerdictNames.Standard, KindId = typed.Kind?.Id };
            if (existing is not null)
            {
                Resubmission again = new(existing, terms, start);
                transition = typed.IsLeftToGitHub
                    ? await ResubmitPullRequestAsync(new MirroredResubmission(reviewed, again, read.Again), cancellationToken)
                    : reviewed.Resubmit(again);
            }
            else
            {
                deliverable.Apply(terms);
                if (typed.Link is { } link)
                    start = await LinkAsync(deliverable, new Linking(link, read.SnapshotOf(link.Address), task, start), cancellationToken);

                if (state.Work is not null)
                    transition = reviewed.AskWork([new Resubmission(deliverable, terms, start)], now);
                else
                {
                    Require([terms]);
                    transition = reviewed.RequestWork(AddReview(task, [new Resubmission(deliverable, terms, start)]), now);
                }
            }

            await AttachAsync(task, [(deliverable, asked)], cancellationToken);
            await followUp.ApplyAsync(task, transition, cancellationToken);
            await TellAskedAsync(task, [deliverable], cancellationToken);
        }, cancellationToken);
    }

    /// <summary>What GitHub says of the pull request a request with a Review type links or asks about again; refuses what <see cref="CheckTypedAsync" /> refuses.</summary>
    private async Task<TypedRead> ReadTypedAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        CheckedTyped typed = await CheckTypedAsync(new Asking(task, await RequireOpenStateAsync(task, cancellationToken), form), cancellationToken);
        long readerId = session.RequirePersonId();
        if (typed.Link is { } link)
            return new TypedRead(await pulls.ReadForLinkAsync([link.Address], readerId, cancellationToken), Again: null);

        return new TypedRead(Linked: null, typed.IsLeftToGitHub ? await pulls.ReadAsync(typed.Existing!.PullRequest!, readerId, cancellationToken) : null);
    }

    /// <summary>What a request with a Review type asks, changing nothing; refuses for every reason but what GitHub says.</summary>
    private async Task<CheckedTyped> CheckTypedAsync(Asking asking, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskReviewState state, RequestApprovalForm form) = asking;
        if (form.Deliverables is not [{ TypeId: { } typeId } asked])
            throw new RefusedException(Refusal.UnknownReviewType);

        if (asked.ExpectedId is not null)
            throw new RefusedException(Refusal.UnknownExpectedDeliverable);

        TypeOffer offer = await types.RequireOfferedAsync(new TypeChoice(task, typeId, ReviewKind.WorkReview), cancellationToken);
        Deliverable? existing = state.Work?.Deliverables.LastOrDefault(deliverable => deliverable.TypeId == typeId);
        long authorId = session.RequirePersonId();
        if (existing is null && task.IsClosed)
            throw new RefusedException(Refusal.ClosedTaskNotReviewed);

        if (existing is not null)
        {
            RequireNeeded(state, existing);
            state.Work!.CheckAskAgain(existing, new ReviewViewer(authorId, CanChange: true, task.IsClosed, IsClosedByReview: new ReviewedTask(task, state).IsClosedByReview))?.ToRefusal().Throw();
            new OwnWork(task, state.ExpectedAs(existing)).RequireOthers(asked.ReviewerIds);
        }

        IReadOnlyList<DeliverableForm> added = existing is null ? [asked] : [];
        PullRequestLink? link = (await RequireLinksAsync(added, cancellationToken)).GetValueOrDefault(asked);
        DeliverableKind? kind = (await kinds.RequireAskedAsync(task, added, cancellationToken)).GetValueOrDefault(asked);
        if (existing is not null)
        {
            kinds.RequireLinkFits(existing, asked.Link);
            await RequireSamePullRequestAsync(existing, asked.PullRequestUrl, cancellationToken);
        }

        if (existing is { IsMirrored: true, PullRequest.IsUnreadable: false } && IsNamingReviewers(asked))
            throw new RefusedException(Refusal.GitHubDecidesReview);

        await HoldAskedAsync(task, asked.ReviewerIds.Concat(existing?.Reviewers.Select(reviewer => reviewer.PersonId) ?? []), cancellationToken);
        bool isLeftToGitHub = link is not null || (existing is { IsMirrored: true } && !IsNamingReviewers(asked));
        string name = existing?.Name ?? offer.Type.Name;
        DeliverableTerms terms = isLeftToGitHub
            ? PullRequestTermsOf(new AskedDeliverable(asked), new PullRequestDefaults(name, existing is null ? offer.Type.ApprovalsAsked : existing.ApprovalsAsked))
            : TermsOf(new AskedDeliverable(asked), new Seating(existing?.PullRequest is null ? (await reviewers.ReadRequirementAsync(task, cancellationToken)).SeatsOn(existing, new OwnWork(task, state.ExpectedAs(existing)).OwnersWith(authorId)) : [], authorId));
        terms = terms with { Name = name, IsTyped = true };
        RequireOptionalLetsNothingGo(new OptionalAsking(state.Work, existing, terms));
        HashSet<long> kept = existing?.Reviewers.Select(reviewer => reviewer.PersonId).ToHashSet() ?? [];
        if (offer.PersonBeforeId is { } beforeId)
            kept.Add(beforeId);

        await RequireReviewersAsync(task, new ReviewerSelection(asked.ReviewerIds, asked.TeamId is { } team ? [team] : [], authorId, kept), cancellationToken);
        return new CheckedTyped(asked, offer.Type, existing, terms) { Kind = kind, Link = link, IsLeftToGitHub = isLeftToGitHub };
    }

    /// <summary>Puts the files the caller uploaded for each of the <paramref name="asked" /> deliverables of <paramref name="task" /> on its current round.</summary>
    private async Task AttachAsync(TaskItem task, IReadOnlyList<(Deliverable Deliverable, DeliverableForm Form)> asked, CancellationToken cancellationToken)
    {
        List<Attachment> uploads = await db.TakeUnsentAsync(new UnsentFileHolder(task.Id, session.RequirePersonId()), asked.SelectMany(pair => pair.Form.Files).Select(file => file.AttachmentId), cancellationToken);
        foreach ((Deliverable deliverable, DeliverableForm form) in asked)
            deliverable.CurrentRound.Attachments.AddRange(uploads.Where(upload => form.Files.Any(file => file.AttachmentId == upload.Id)));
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

    private async Task TellAskedAsync(TaskItem task, IReadOnlyList<Deliverable> deliverables, CancellationToken cancellationToken)
    {
        List<ReviewAsk> asks = deliverables.Where(deliverable => !deliverable.IsOver && deliverable.Reviewers.Count > 0)
            .Select(deliverable => new ReviewAsk(deliverable.CurrentRound, deliverable.Reviewers.Select(reviewer => reviewer.PersonId).ToList()))
            .ToList();
        await notices.ProduceReviewRequestedAsync(task, asks, cancellationToken);
        await TellTeamsAskedAsync(task, deliverables, cancellationToken);
    }

    /// <summary>Tells the teams that <paramref name="deliverables" /> of <paramref name="task" /> wait to be routed by.</summary>
    private async Task TellTeamsAskedAsync(TaskItem task, IReadOnlyList<Deliverable> deliverables, CancellationToken cancellationToken)
    {
        foreach (IGrouping<long, Deliverable> teamGroup in deliverables.Where(deliverable => !deliverable.IsOver && deliverable.TeamId is not null).GroupBy(deliverable => deliverable.TeamId!.Value))
            await notices.ProduceTeamReviewRequestedAsync(task, new TeamReviewAsk(teamGroup.Key, teamGroup.Select(deliverable => deliverable.CurrentRound).ToList()), cancellationToken);
    }

    /// <summary>Adds the first review of <paramref name="task" />, asking for the new deliverables of <paramref name="asked" />.</summary>
    private WorkReview AddReview(TaskItem task, IReadOnlyList<Resubmission> asked)
    {
        WorkReview added = new() { TaskId = task.Id };
        db.WorkReviews.Add(added);
        foreach (Resubmission asking in asked)
        {
            asking.Deliverable.Apply(asking.Terms);
            added.Add(asking.Deliverable, asking.Start);
        }

        return added;
    }

    private async Task<IReadOnlyList<OfferedReviewType>> ReadOfferedAsync(TaskItem task, KindOffering offeredKinds, CancellationToken cancellationToken)
    {
        IReadOnlyList<TypeOffer> offers = await types.ReadOfferedAsync(task, cancellationToken);
        if (offers.Count == 0)
            return [];

        long authorId = session.RequirePersonId();
        WorkReview? review = await reviews.FindAsync(task.Id, cancellationToken);
        HashSet<long> eligible = (await reviewers.ReadEligibleAsync(task, cancellationToken)).Select(person => person.Id).ToHashSet();
        WorkingCalendar calendar = await calendars.ReadCalendarAsync(clock, cancellationToken);
        return offers.Select(offer =>
        {
            ReviewType type = offer.Type;
            bool isShared = offers.Count(other => string.Equals(other.Type.Name, type.Name, StringComparison.CurrentCultureIgnoreCase)) > 1;
            bool isPersonAsked = type.DefaultReviewer == DefaultReviewer.PersonBefore;
            long? askableId = offer.PersonBeforeId is { } beforeId && beforeId != authorId && eligible.Contains(beforeId) ? beforeId : null;
            Deliverable? asked = review?.Deliverables.LastOrDefault(deliverable => deliverable.TypeId == type.Id);
            return OfferedReviewType.From(type, new OfferedDefaults(
                isShared ? type.Team.Name : null,
                isPersonAsked ? askableId : null,
                isPersonAsked || offer.PersonBeforeId is null ? null : offer.SourceTeamId,
                DefaultDueOf(new TypedRound(type, asked), calendar).Date,
                review?.Deliverables.Any(deliverable => deliverable.TypeId == type.Id && deliverable.IsPending) ?? false,
                offeredKinds.IdPreselectedBy(offer)));
        }).ToList();
    }

    /// <summary>The reviews of the task; refuses when it is closed other than by its review.</summary>
    private async Task<TaskReviewState> RequireOpenStateAsync(TaskItem task, CancellationToken cancellationToken)
    {
        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        return task.IsClosed && !new ReviewedTask(task, state).IsClosedByReview ? throw new RefusedException(Refusal.ClosedTaskNotReviewed) : state;
    }

    /// <summary>What a request without a Review type asks, changing nothing; refuses for every reason but what GitHub says.</summary>
    private async Task<CheckedRequest> CheckRequestAsync(Asking asking, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskReviewState state, RequestApprovalForm form) = asking;
        if (state is { Work: not null, Expected.Count: 0 })
            throw new RefusedException(Refusal.ReviewAlreadyRequested);

        IReadOnlyList<AskedDeliverable> named = await expected.RequireAskedAsync(task, form.Deliverables, cancellationToken);
        List<Deliverable> askedAgain = named.Select(next => next.Item?.Deliverable).OfType<Deliverable>().ToList();
        if (askedAgain.Exists(deliverable => deliverable.IsPending))
            throw new RefusedException(Refusal.ReviewStillPending);

        IReadOnlyDictionary<DeliverableForm, PullRequestLink> links = await RequireLinksAsync(form.Deliverables, cancellationToken);
        await kinds.RequireAskedAsync(task, named.Where(next => next.Item is null).Select(next => next.Form), cancellationToken);
        long authorId = session.RequirePersonId();
        await HoldAskedAsync(task, NamedIn(form), cancellationToken);
        ReviewRequirement requirement = await reviewers.ReadRequirementAsync(task, cancellationToken);
        List<(AskedDeliverable Asked, DeliverableTerms Terms)> asked = named.Select(next =>
        {
            DeliverableTerms terms = links.TryGetValue(next.Form, out PullRequestLink? link)
                ? PullRequestTermsOf(next, new PullRequestDefaults(DefaultNameOf(form, link.Address)))
                : TermsOf(next, new Seating(requirement.SeatsOn(next.Item?.Deliverable, new OwnWork(task, next.Item).OwnersWith(authorId)), authorId));
            return (next, terms with { IsTyped = next.Item is not null });
        }).ToList();
        Require([.. asked.Select(pair => pair.Terms), .. (state.Work?.Deliverables ?? []).Except(askedAgain).Select(standing => StandingTermsOf(standing, state.ExpectedAs(standing)))]);
        HashSet<long> kept = await ReadOwnApproversAsync(task, named.Select(next => (next.Item, (IEnumerable<long>)next.Form.ReviewerIds)).ToList(), cancellationToken);
        await RequireReviewersAsync(task, new ReviewerSelection(NamedIn(form), TeamsIn(form), authorId, kept), cancellationToken);
        return new CheckedRequest(asked, links);
    }

    /// <summary>What a change of a request asks, changing nothing; refuses for every reason but what GitHub says.</summary>
    private async Task<CheckedChange> CheckChangeAsync(Asking asking, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskReviewState state, RequestApprovalForm form) = asking;
        WorkReview review = state.Work ?? throw new RefusedException(Refusal.NoReview);
        long personId = session.RequirePersonId();
        review.CheckChange(new ReviewViewer(personId, CanChange: true, task.IsClosed))?.ToRefusal().Throw();
        if (NamedIn(form).Contains(personId))
            throw new RefusedException(Refusal.AuthorCannotReview);

        List<long> named = form.Deliverables.Select(deliverable => deliverable.Id).OfType<long>().ToList();
        if (named.Distinct().Count() != named.Count || named.Any(id => review.Deliverables.All(deliverable => deliverable.Id != id)))
            throw new RefusedException(Refusal.UnknownDeliverable);

        List<DeliverableForm> added = form.Deliverables.Where(deliverable => deliverable.Id is null).ToList();
        if (added.Any(deliverable => deliverable.ExpectedId is not null))
            throw new RefusedException(Refusal.UnknownExpectedDeliverable);

        IReadOnlyDictionary<DeliverableForm, PullRequestLink> links = await RequireLinksAsync(added, cancellationToken);
        IReadOnlyDictionary<DeliverableForm, DeliverableKind> kindOf = await kinds.RequireAskedAsync(task, added, cancellationToken);
        await HoldAskedAsync(task, NamedIn(form).Concat(SeatsOf(review).Select(seat => seat.Person)), cancellationToken);
        ReviewRequirement requirement = await reviewers.ReadRequirementAsync(task, cancellationToken);
        List<(Deliverable? Existing, DeliverableTerms Terms, DeliverableForm Form)> asked = form.Deliverables.Select(deliverableForm =>
        {
            Deliverable? existing = review.Deliverables.SingleOrDefault(deliverable => deliverable.Id == deliverableForm.Id);
            ExpectedDeliverable? item = state.ExpectedAs(existing);
            AskedDeliverable next = new(deliverableForm);
            long authorId = existing?.CurrentRound.AuthorId ?? personId;
            DeliverableTerms terms = links.TryGetValue(deliverableForm, out PullRequestLink? link)
                ? PullRequestTermsOf(next, new PullRequestDefaults(DefaultNameOf(form, link.Address)))
                : existing is { IsMirrored: true, PullRequest: { } pull } && !IsNamingReviewers(deliverableForm)
                    ? PullRequestTermsOf(next, new PullRequestDefaults(DefaultNameOf(form, new PullRequestAddress(pull.Owner, pull.Repository, pull.Number))))
                    : TermsOf(next, new Seating(existing?.PullRequest is null ? requirement.SeatsOn(existing, new OwnWork(task, item).OwnersWith(authorId)) : [], authorId));
            new OwnWork(task, item).RequireOthers(existing is { Outcome: ReviewOutcome.Approved } ? deliverableForm.ReviewerIds.Where(id => !existing.IsReviewer(id)).ToList() : deliverableForm.ReviewerIds);

            if (item is not null)
                terms = terms with { IsOptional = item.State == ExpectedState.NotNeeded && existing!.IsOptional };

            return (existing, existing is { TypeName.Length: > 0 } || item is not null ? terms with { Name = existing!.Name, IsTyped = true } : terms with { IsTyped = existing is { IsLetGo: true } }, deliverableForm);
        }).ToList();
        foreach ((Deliverable? existing, _, DeliverableForm deliverableForm) in asked.Where(pair => pair.Existing is not null))
            kinds.RequireLinkFits(existing!, deliverableForm.Link);

        Require(asked.Select(pair => pair.Terms).ToList());
        List<Deliverable> taken = asked.Where(pair => pair.Existing is { IsMirrored: true } && IsNamingReviewers(pair.Form)).Select(pair => pair.Existing!).ToList();
        if (taken.Any(deliverable => !deliverable.PullRequest!.IsUnreadable))
            throw new RefusedException(Refusal.GitHubDecidesReview);

        bool isReviewing = review.Deliverables.Any(deliverable => deliverable.IsReviewer(personId));
        if (isReviewing && asked.Any(pair => pair.Terms.ReviewerIds.Contains(personId)))
            throw new RefusedException(Refusal.AuthorCannotReview);

        List<Deliverable> removed = review.Deliverables.Where(deliverable => !named.Contains(deliverable.Id) && !deliverable.IsSetAside && state.ExpectedAs(deliverable) is not { State: ExpectedState.NotNeeded }).ToList();
        if (removed.Any(deliverable => deliverable.HasVerdicts))
            throw new RefusedException(Refusal.DeliverableHasVerdicts);

        long[] removedRoundIds = removed.SelectMany(deliverable => deliverable.Rounds).Select(round => round.Id).ToArray();
        if (await db.Attachments.IgnoreQueryFilters().AnyAsync(attachment => attachment.ReviewRoundId != null && removedRoundIds.Contains(attachment.ReviewRoundId.Value), cancellationToken))
            throw new RefusedException(Refusal.DeliverableHasAttachments);

        if (asked.Any(pair => pair.Terms.IsOptional && pair.Existing is { CanBecomeOptional: false }))
            throw new RefusedException(Refusal.DeliverableSentBack);

        HashSet<long> kept = SeatsOf(review).Select(seat => seat.Person).ToHashSet();
        List<(ExpectedDeliverable? Item, IEnumerable<long> PersonIds)> newlyNamed = asked.Select(pair => (state.ExpectedAs(pair.Existing), pair.Form.ReviewerIds.Where(id => pair.Existing?.StandingOf(id) is null))).ToList();
        kept.UnionWith(await ReadOwnApproversAsync(task, newlyNamed, cancellationToken));
        List<long> newlyAsked = newlyNamed.SelectMany(ask => ask.PersonIds).Distinct().ToList();
        await RequireReviewersAsync(task, new ReviewerSelection(newlyAsked, TeamsIn(form), personId, kept), cancellationToken);
        return new CheckedChange(review, kindOf, links) { Asked = asked, Taken = taken, Removed = removed };
    }

    /// <summary>The deliverable a new round is asked of; refuses when the caller may not ask one with the link of <paramref name="form" />.</summary>
    private Deliverable RequireResubmittable(ReviewedTask reviewed, ResubmitForm form)
    {
        Deliverable deliverable = RequireDeliverable(reviewed.Reviews.Work ?? throw new RefusedException(Refusal.NoReview), form.DeliverableId);
        RequireNeeded(reviewed.Reviews, deliverable);
        deliverable.CheckResubmit(new ReviewViewer(session.RequirePersonId(), CanChange: true, reviewed.Task.IsClosed, IsClosedByReview: reviewed.IsClosedByReview))?.ToRefusal().Throw();
        if (form.Link is not null)
            kinds.RequireLinkFits(deliverable, form.Link);

        return deliverable;
    }

    /// <summary>The pull request each of <paramref name="forms" /> that names one links, without asking GitHub.</summary>
    private async Task<IReadOnlyDictionary<DeliverableForm, PullRequestLink>> RequireLinksAsync(IReadOnlyList<DeliverableForm> forms, CancellationToken cancellationToken)
    {
        List<DeliverableForm> linking = forms.Where(form => form.IsPullRequest).ToList();
        IReadOnlyList<PullRequestLink> links = await pulls.RequireLinksAsync(linking.Select(form => form.PullRequestUrl).ToList(), cancellationToken);
        return linking.Zip(links).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    /// <summary>Refuses an address typed for <paramref name="existing" />, empty for none, that is not the one of its pull request.</summary>
    private async Task RequireSamePullRequestAsync(Deliverable existing, string url, CancellationToken cancellationToken)
    {
        string typed = url.Trim();
        if (typed.Length == 0 || string.Equals(typed, existing.PullRequest?.Url, StringComparison.OrdinalIgnoreCase))
            return;

        if (existing.PullRequest is not { } pull || (await pulls.RequireLinksAsync([typed], cancellationToken))[0].Address != new PullRequestAddress(pull.Owner, pull.Repository, pull.Number))
            throw new RefusedException(Refusal.DeliverableKindCarriesOther);
    }

    /// <summary>
    ///     What GitHub says of the pull requests a request links, read only once <paramref name="check" />, which names them, refuses nothing;
    ///     none when it links none.
    /// </summary>
    private async Task<IReadOnlyDictionary<PullRequestAddress, PullRequestSnapshot>> ReadLinksAsync(LinkAsking asking, Func<TaskItem, Task<IReadOnlyDictionary<DeliverableForm, PullRequestLink>>> check, CancellationToken cancellationToken)
    {
        if (asking.Count == 0)
            return new Dictionary<PullRequestAddress, PullRequestSnapshot>();

        if (asking.Count > RequestApprovalForm.MAX_NEW_PULL_REQUESTS)
            throw new RefusedException(Refusal.TooManyPullRequestsAsked);

        IReadOnlyDictionary<DeliverableForm, PullRequestLink> links = await check(await tasks.FindForChangeAsync(asking.TaskId, cancellationToken));
        return await pulls.ReadForLinkAsync(links.Values.Select(link => link.Address).Distinct().ToList(), session.RequirePersonId(), cancellationToken);
    }

    /// <summary>What GitHub says of the pull request a new round is asked about, once nothing else refuses the round; null when GitHub does not decide the deliverable.</summary>
    private async Task<PullRequestRead?> ReadLinkedAsync(ResubmitForm form, CancellationToken cancellationToken)
    {
        if (!await db.PullRequests.AnyAsync(pull => pull.DeliverableId == form.DeliverableId && pull.Deliverable.Review.TaskId == form.TaskId, cancellationToken))
            return null;

        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        Deliverable deliverable = RequireResubmittable(new ReviewedTask(task, await reviews.FindStateAsync(task, cancellationToken)), form);
        return deliverable.IsMirrored ? await pulls.ReadAsync(deliverable.PullRequest!, session.RequirePersonId(), cancellationToken) : null;
    }

    /// <summary>Makes a deliverable the linked pull request, and the round it starts with one GitHub decides.</summary>
    private async Task<RoundStart> LinkAsync(Deliverable deliverable, Linking linking, CancellationToken cancellationToken)
    {
        (PullRequestLink link, PullRequestSnapshot snapshot, TaskItem task, RoundStart start) = linking;
        PullRequest pull = deliverable.PullRequest ??= new PullRequest();
        (pull.Owner, pull.Repository, pull.Number, pull.Url) = (link.Address.Owner, link.Address.Repository, link.Address.Number, link.Url);
        return start.MirroredIn(task.Project, await pulls.ReadingOfAsync(snapshot, cancellationToken));
    }

    /// <summary>What <paramref name="standing" />, which a request leaves as it is, adds to the rules on the names of a review: nothing when a type, an Expected deliverable, also one that let go of it, or nobody names it.</summary>
    /// <param name="standing">A deliverable the review has.</param>
    /// <param name="item">The Expected deliverable that stands as it; null for none.</param>
    private static DeliverableTerms StandingTermsOf(Deliverable standing, ExpectedDeliverable? item) =>
        new(standing.Name, standing.IsOptional, [], [], standing.Rule, standing.ApprovalsAsked, IsTyped: standing.TypeName.Length > 0 || standing.Name.Length == 0 || standing.IsLetGo || item is not null);

    private static DeliverableTerms PullRequestTermsOf(AskedDeliverable asked, PullRequestDefaults defaults)
    {
        int approvals = asked.Form.ApprovalsAsked ?? defaults.ApprovalsAsked ?? Deliverable.DEFAULT_GITHUB_APPROVALS;
        if (approvals < 1)
            throw new RefusedException(Refusal.InvalidApprovalCount);

        return new DeliverableTerms(asked.Name.Length == 0 ? defaults.Name : asked.Name, asked.IsOptional, [], [], ApprovalRule.AtLeast, approvals);
    }

    /// <summary>What a pull request its Author names nothing is called: nothing when it is the only deliverable asked.</summary>
    private static string DefaultNameOf(RequestApprovalForm form, PullRequestAddress address) => form.Deliverables.Count > 1 ? NameOf(address) : string.Empty;

    private static string NameOf(PullRequestAddress address)
    {
        string name = $"{address.Repository}#{address.Number.ToInvariantString()}";
        return name.Length > Deliverable.MAX_NAME_LENGTH ? name[^Deliverable.MAX_NAME_LENGTH..] : name;
    }

    private static bool IsNamingReviewers(DeliverableForm form) => form.ReviewerIds.Count > 0 || form.TeamId is not null;

    /// <summary>The due date of a round <paramref name="form" /> asks for; refuses with <see cref="Refusal.AnswerDueInPast" /> when it is past.</summary>
    private static ReviewDue DueOf(DeliverableForm form, WorkingCalendar calendar)
    {
        RequireDueAhead(form, new EarliestDue(calendar.Today));
        return form.DueDate is { } date ? ReviewDue.On(calendar, (calendar.Now, date)) : ReviewDue.In(calendar, ReviewDue.DEFAULT_WORKING_DAYS);
    }

    private static void RequireDueAhead(DeliverableForm form, EarliestDue earliest)
    {
        if (earliest.IsBrokenBy(form.DueDate))
            throw new RefusedException(Refusal.AnswerDueInPast);
    }

    /// <summary>The due date a typed round gets unless one is named: as many working days as the round before, or as its type says.</summary>
    private static ReviewDue DefaultDueOf(TypedRound round, WorkingCalendar calendar) =>
        round.Asked is null ? ReviewDue.In(calendar, round.Type.DueWorkingDays) : ReviewDue.Again(calendar, round.Asked.CurrentRound.DueWorkingDays);

    private static List<long> NamedIn(RequestApprovalForm form) => form.Deliverables.SelectMany(deliverable => deliverable.ReviewerIds).Distinct().ToList();

    private static List<long> TeamsIn(RequestApprovalForm form) => form.Deliverables.Select(deliverable => deliverable.TeamId).OfType<long>().Distinct().ToList();

    private static HashSet<(long Deliverable, long Person)> SeatsOf(WorkReview review) =>
        review.Deliverables.SelectMany(deliverable => deliverable.Reviewers.Select(reviewer => (deliverable.Id, reviewer.PersonId))).ToHashSet();

    private static HashSet<(long Deliverable, long Team)> TeamSeatsOf(WorkReview review) =>
        review.Deliverables.Where(deliverable => deliverable.TeamId is not null).Select(deliverable => (deliverable.Id, deliverable.TeamId!.Value)).ToHashSet();

    /// <summary>The ids of those who are named only for Expected deliverables of <paramref name="task" /> they are to approve, out of <paramref name="asks" />, each with the ids of who it names.</summary>
    private async Task<HashSet<long>> ReadOwnApproversAsync(TaskItem task, IReadOnlyList<(ExpectedDeliverable? Item, IEnumerable<long> PersonIds)> asks, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<ExpectedDeliverable, ExpectedApproverView> approvers = await expected.FindApproversAsync(task, asks.Select(ask => ask.Item).OfType<ExpectedDeliverable>().ToList(), cancellationToken);
        List<(long? ApproverId, IEnumerable<long> PersonIds)> named = asks.Select(ask => (ask.Item is null ? null : approvers.GetValueOrDefault(ask.Item)?.Who.PersonId, ask.PersonIds)).ToList();
        return named.Select(ask => ask.ApproverId).OfType<long>().Where(id => named.Where(ask => ask.PersonIds.Contains(id)).All(ask => ask.ApproverId == id)).ToHashSet();
    }

    /// <summary>Whom the next round of <paramref name="deliverable" /> of <paramref name="reviewed" /> asks: those its last one did, or whoever is to approve the Expected deliverable that stands as it, when the last one did not ask them.</summary>
    private async Task<RoundSeats> SeatsAgainAsync(ReviewedTask reviewed, Deliverable deliverable, CancellationToken cancellationToken) =>
        reviewed.Reviews.ExpectedAs(deliverable) is { } item && (await expected.FindApproversAsync(reviewed.Task, [item], cancellationToken)).GetValueOrDefault(item)?.Who is { } approver && !ExpectedDeliverable.IsAsked(approver, deliverable)
            ? new RoundSeats(approver.PersonId is { } personId ? [personId] : [], approver.TeamId, [])
            : new RoundSeats(deliverable.Reviewers.Select(reviewer => reviewer.PersonId).ToList(), deliverable.TeamId, deliverable.Reviewers.Select(reviewer => reviewer.TeamId).OfType<long>().ToList());

    /// <summary>Refuses when <paramref name="deliverable" /> is that of an Expected deliverable marked Not needed.</summary>
    private static void RequireNeeded(TaskReviewState state, Deliverable deliverable)
    {
        if (state.ExpectedAs(deliverable) is { State: ExpectedState.NotNeeded })
            throw new RefusedException(Refusal.ExpectedDeliverableNotNeeded);
    }

    /// <summary>What the form asks of a deliverable seated as <paramref name="seating" /> says, with the required reviewers added to one that is not optional.</summary>
    private static DeliverableTerms TermsOf(AskedDeliverable next, Seating seating)
    {
        DeliverableForm form = next.Form;
        IReadOnlyList<long> asked = next.IsOptional ? [] : seating.RequiredIds;
        List<long> reviewers = form.ReviewerIds.Concat(asked.Except(form.ReviewerIds)).ToList();
        if (VerdictRule.Check(new ReviewRequest(seating.AuthorId, reviewers, form.Rule, form.ApprovalsAsked, form.TeamId)) is { } denial)
            throw new RefusedException(RefusalOf(denial));

        return new DeliverableTerms(next.Name, next.IsOptional, reviewers, asked, form.Rule, form.ApprovalsAsked, form.TeamId, Link: form.Link.Trim());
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
        VerdictDenial.WorkChanged => Refusal.ReviewedWorkChanged,
        VerdictDenial.RequiredReviewerCannotDecline => Refusal.RequiredReviewerCannotDecline,
        VerdictDenial.AlreadyReviewer => Refusal.AlreadyReviewer,
        VerdictDenial.AuthorCannotReview => Refusal.AuthorCannotReview,
        VerdictDenial.RejectNotOffered => Refusal.RejectNotOffered,
        VerdictDenial.NothingToChange => Refusal.NoVerdictToChange,
        VerdictDenial.SameVerdict => Refusal.SameVerdict,
        VerdictDenial.ChangedAfterNewRound => Refusal.VerdictChangeAfterNewRound,
        VerdictDenial.ChangedAfterStatusSet => Refusal.VerdictChangeAfterStatusSet,
        VerdictDenial.ChangedAfterNextCopy => Refusal.VerdictChangeAfterNextCopy,
        VerdictDenial.ChangedAfterReturn => Refusal.VerdictChangeAfterReturn,
        _ => throw new ArgumentOutOfRangeException(nameof(denial)),
    };

    /// <summary>Refuses unless every named reviewer and team is active, eligible and allowed for the caller.</summary>
    private async Task RequireReviewersAsync(TaskItem task, ReviewerSelection selection, CancellationToken cancellationToken)
    {
        await db.RequireTeamsInUseAsync(selection.TeamIds, cancellationToken);
        if (selection.ReviewerIds.Count == 0)
            return;

        await reviewers.RequireAbleAsync(AskedPeople.On(task, selection.ReviewerIds), cancellationToken);
        IReadOnlyList<PersonSummary> direct = await reviewers.ReadDirectCandidatesAsync(task, selection.AuthorId, cancellationToken);
        if (selection.ReviewerIds.Any(id => !selection.KeptIds.Contains(id) && direct.All(person => person.Id != id)))
            throw new RefusedException(Refusal.ReviewReviewerNotAllowed);
    }

    /// <summary>Holds the people with <paramref name="personIds" /> and those the owning project of <paramref name="task" /> requires until the open transaction ends.</summary>
    private async Task HoldAskedAsync(TaskItem task, IEnumerable<long> personIds, CancellationToken cancellationToken)
    {
        List<long> required = await db.ProjectRequiredReviewers.Where(rule => rule.ProjectId == task.ProjectId).Select(rule => rule.PersonId).ToListAsync(cancellationToken);
        await db.HoldPeopleSharedAsync(personIds.Union(required).ToArray(), cancellationToken);
    }

    /// <summary>The people <paramref name="requirement" /> requires of an Author with <paramref name="authorId" /> who can no longer review, by name.</summary>
    private async Task<IReadOnlyList<PersonSummary>> ReadUnableAsync(ReviewRequirement requirement, long authorId, CancellationToken cancellationToken)
    {
        IReadOnlyList<long> unable = requirement.UnableOn(deliverable: null, authorId);
        return unable.Count == 0 ? [] : PersonSummary.ByName(await db.People.AsNoTracking().Where(person => unable.Contains(person.Id)).ToListAsync(cancellationToken));
    }

    /// <summary>Those on the review of <paramref name="task" /> who are asked in place of someone <paramref name="requirement" /> requires.</summary>
    private async Task<IReadOnlyList<StandIn>> ReadStandInsAsync(TaskItem task, ReviewRequirement requirement, CancellationToken cancellationToken)
    {
        if (requirement.RequiredIds.Count == 0 || await reviews.FindAsync(task.Id, cancellationToken) is not { } review)
            return [];

        return review.Deliverables.SelectMany(deliverable => deliverable.Reviewers
                .Where(reviewer => requirement.AbleIds.Contains(reviewer.PersonId))
                .SelectMany(reviewer => reviewer.StandsInForIds.Where(requirement.RequiredIds.Contains).Select(requiredId => new StandIn(deliverable.Id, requiredId, PersonSummary.From(reviewer.Person)))))
            .ToList();
    }

    /// <summary>A request for a review, or a change of one, for a task and its reviews.</summary>
    private readonly record struct Asking(TaskItem Task, TaskReviewState Reviews, RequestApprovalForm Form);

    /// <summary>A change of a request that nothing but what GitHub says refuses.</summary>
    private sealed record CheckedChange(WorkReview Review, IReadOnlyDictionary<DeliverableForm, DeliverableKind> KindOf, IReadOnlyDictionary<DeliverableForm, PullRequestLink> Links)
    {
        /// <summary>The terms of each deliverable asked, with the one it changes; null for a new one.</summary>
        public required IReadOnlyList<(Deliverable? Existing, DeliverableTerms Terms, DeliverableForm Form)> Asked { get; init; }

        /// <summary>The pull requests that reviewers named in Hasana take over from GitHub.</summary>
        public required IReadOnlyList<Deliverable> Taken { get; init; }

        public required IReadOnlyList<Deliverable> Removed { get; init; }
    }

    /// <summary>A request that nothing but what GitHub says refuses, with the terms of each of its deliverables.</summary>
    private readonly record struct CheckedRequest(IReadOnlyList<(AskedDeliverable Asked, DeliverableTerms Terms)> Asked, IReadOnlyDictionary<DeliverableForm, PullRequestLink> Links);

    /// <summary>A request with a Review type that nothing but what GitHub says refuses, with the deliverable already asked with that type if the review has one.</summary>
    private sealed record CheckedTyped(DeliverableForm Form, ReviewType Type, Deliverable? Existing, DeliverableTerms Terms)
    {
        /// <summary>The kind a new deliverable is asked as; null for none.</summary>
        public DeliverableKind? Kind { get; init; }

        /// <summary>The pull request a new deliverable links; null for none.</summary>
        public PullRequestLink? Link { get; init; }

        /// <summary>Whether GitHub decides the round asked for.</summary>
        public bool IsLeftToGitHub { get; init; }
    }

    /// <summary>How many new pull requests a request about a task links.</summary>
    private readonly record struct LinkAsking(long TaskId, int Count);

    /// <summary>A pull request about to be linked to a deliverable of a task, with what GitHub says of it, and the round that starts with it.</summary>
    private readonly record struct Linking(PullRequestLink Link, PullRequestSnapshot Snapshot, TaskItem Task, RoundStart Start);

    /// <summary>A new round of a pull request, with what GitHub says of it now.</summary>
    private readonly record struct MirroredResubmission(ReviewedTask Reviewed, Resubmission Asked, PullRequestRead? Read);

    /// <summary>Terms asked with a type, on a deliverable the review has or a new one.</summary>
    private readonly record struct OptionalAsking(WorkReview? Review, Deliverable? Existing, DeliverableTerms Terms);

    /// <summary>A deliverable of a task, as whose own work it counts: that of its Author, and of the assignee when it is <paramref name="Item" />, an Expected deliverable; null for none.</summary>
    private readonly record struct OwnWork(TaskItem Task, ExpectedDeliverable? Item)
    {
        private long? AssigneeId => Item is null ? null : Task.AssigneeId;

        /// <summary>The ids of those whose own work it is, once the person with <paramref name="authorId" /> asks.</summary>
        public IReadOnlyList<long> OwnersWith(long authorId) => AssigneeId is { } assigneeId ? [authorId, assigneeId] : [authorId];

        /// <summary>Refuses when the assignee is among <paramref name="personIds" />, who are asked to approve it.</summary>
        public void RequireOthers(IReadOnlyCollection<long> personIds)
        {
            if (AssigneeId is { } assigneeId && personIds.Contains(assigneeId))
                throw new RefusedException(Refusal.AssigneeNotApprover);
        }
    }

    /// <summary>What a pull request is called, and how many approvals it asks, unless its form says; null for <see cref="Deliverable.DEFAULT_GITHUB_APPROVALS" />.</summary>
    private readonly record struct PullRequestDefaults(string Name, int? ApprovalsAsked = null);

    private readonly record struct ReviewerSelection(IReadOnlyList<long> ReviewerIds, IReadOnlyList<long> TeamIds, long AuthorId, IReadOnlySet<long> KeptIds);

    /// <summary>Whom a next round asks: the people, the team that routes it, null for none, and the teams the people came through.</summary>
    private readonly record struct RoundSeats(IReadOnlyList<long> PersonIds, long? TeamId, IReadOnlyList<long> ComingFromIds)
    {
        public IEnumerable<long> AllTeamIds => ComingFromIds.Concat(TeamId is { } id ? [id] : []).Distinct();
    }

    /// <summary>Who is required on a deliverable, never those whose own work it is, and who asks for its current round.</summary>
    private readonly record struct Seating(IReadOnlyList<long> RequiredIds, long AuthorId);

    /// <summary>What GitHub says of the pull request a request with a Review type links, or of the one it asks about again.</summary>
    private readonly record struct TypedRead(IReadOnlyDictionary<PullRequestAddress, PullRequestSnapshot>? Linked, PullRequestRead? Again)
    {
        /// <summary>What GitHub says of the linked pull request at <paramref name="address" />; refused when it was not asked.</summary>
        public PullRequestSnapshot SnapshotOf(PullRequestAddress address) => Linked?.GetValueOrDefault(address) ?? throw new RefusedException(Refusal.UnknownPullRequest);
    }

    /// <summary>A round asked with a type, of the deliverable already asked with it if the review has one.</summary>
    private readonly record struct TypedRound(ReviewType Type, Deliverable? Asked);

    /// <summary>The verdicts a change took the place of, and the transition it made on their task.</summary>
    private readonly record struct VerdictReplaced(TaskItem Task, ReviewTransition Transition, IReadOnlyList<ReviewVerdict> Replaced);
}
