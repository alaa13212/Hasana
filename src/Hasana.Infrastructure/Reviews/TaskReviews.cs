using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviews(HasanaDbContext db, ICurrentSession session, IVisibility visibility, IWorkingCalendarService calendars, IReviewTypes types, TimeProvider clock) : ITaskReviews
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
        return new TaskReviewState(review, decisions, task.Project.ShouldCompleteOnApproval) { Return = await types.ReadReturnAsync(task, cancellationToken) };
    }

    public async Task<IReadOnlyList<DecisionRequestView>> ReadDecisionsAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        List<DecisionRequest> decisions = await db.DecisionRequests.AsNoTrackingWithIdentityResolution()
            .IncludeSuperseding()
            .Include(decision => decision.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Author)
            .Include(decision => decision.Rounds).ThenInclude(round => round.Decider)
            .Include(decision => decision.Rounds).ThenInclude(round => round.Team)
            .Include(decision => decision.Rounds).ThenInclude(round => round.Options.OrderBy(option => option.Position))
            .Include(decision => decision.Rounds).ThenInclude(round => round.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .Where(decision => decision.TaskId == task.Id)
            .OrderBy(decision => decision.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        long viewerId = session.RequirePersonId();
        (TeamTree tree, WorkspaceStanding standing) = await ReadDispatchStandingAsync(viewerId, decisions.Any(d => d.CurrentRound.TeamId is not null), cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        HashSet<long> readableProjectIds = await ReadableSupersedingProjectsAsync(decisions, cancellationToken);
        return decisions.Select(decision =>
        {
            bool canRoute = decision.CurrentRound.TeamId is { } teamId && tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch);
            bool isLate = !task.IsClosed && decision.IsAnswerLate(today);
            return ViewOf(decision, new DecisionReading(new ReviewViewer(viewerId, canChange, task.IsClosed, canRoute), isLate, readableProjectIds));
        }).ToList();
    }

    public async Task<WorkReviewView?> ReadAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        WorkReview? review = await db.WorkReviews.AsNoTrackingWithIdentityResolution()
            .Include(item => item.Deliverables.OrderBy(deliverable => deliverable.Id)).ThenInclude(deliverable => deliverable.Team)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Reviewers).ThenInclude(reviewer => reviewer.Person)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Author)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Verdicts.OrderBy(verdict => verdict.Id)).ThenInclude(verdict => verdict.Reviewer)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
        if (review is null)
            return null;

        long viewerId = session.RequirePersonId();
        ReviewViewer viewer = new(viewerId, canChange, task.IsClosed, IsClosedByReview: review.IsClosing(task.Status));
        WorkReviewRights rights = review.RightsFor(viewer);
        (TeamTree tree, WorkspaceStanding standing) = await ReadDispatchStandingAsync(viewerId, review.Deliverables.Any(d => d.TeamId is not null), cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        List<DeliverableView> deliverables = review.Deliverables.Select(deliverable =>
        {
            bool canRoute = deliverable.TeamId is { } teamId && tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch);
            bool isLate = !task.IsClosed && deliverable.IsReviewLate(today);
            return ViewOf(deliverable, viewer with { CanRoute = canRoute }) with { IsLate = isLate };
        }).ToList();
        return new WorkReviewView(review.Outcome, review.IsWithdrawn, deliverables, rights.CanChange, rights.CanCancel);
    }

    /// <summary>The ids of the projects the caller may read among those of the Recorded decisions that supersede <paramref name="decisions" />.</summary>
    private async Task<HashSet<long>> ReadableSupersedingProjectsAsync(List<DecisionRequest> decisions, CancellationToken cancellationToken)
    {
        long[] projectIds = decisions.SelectMany(decision => decision.SupersededBy).Select(link => link.Decision.ProjectId).Distinct().ToArray();
        if (projectIds.Length == 0)
            return [];

        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        return (await db.Projects.Where(scope.Projects).Where(project => projectIds.Contains(project.Id)).Select(project => project.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    /// <summary>The view of <paramref name="decision" />, read with the standing Recorded decisions that supersede it, as <paramref name="reading" /> sees it.</summary>
    private static DecisionRequestView ViewOf(DecisionRequest decision, DecisionReading reading)
    {
        DecisionRights rights = decision.RightsFor(reading.Viewer);
        SupersededDecision[] readableSuperseding = decision.SupersededBy.Where(link => reading.ReadableProjectIds.Contains(link.Decision.ProjectId)).ToArray();
        return new DecisionRequestView(decision.Id, decision.Version, decision.IsRequired, decision.IsWaiting, decision.IsOpen, decision.IsDecided,
            decision.Rounds.Select(round => ViewOf(round, rights.CanAttach && round == decision.CurrentRound) with { Names = decision.Outcomes }).ToList(),
            rights.CanAnswer,
            rights.CanChange,
            rights.CanAskAgain,
            rights.CanWithdraw,
            rights.CanAttach,
            rights.CanRoute,
            reading.IsLate,
            decision.TypeName,
            decision.SupersededBy.Count > 0,
            SupersedingDecisionView.From(readableSuperseding));
    }

    private static DecisionRoundView ViewOf(DecisionRound round, bool canRemove) =>
        new(round.Number, PersonSummary.From(round.Author), round.Decider is null ? null : PersonSummary.From(round.Decider),
            round.Question, round.Context, round.AnswerDue,
            round.Options.Select(option => new DecisionOptionView(option.Id, option.Name, option.TradeOff, option.IsChosen)).ToList(),
            round.AskedAt, round.Outcome, round.Answer, round.DecidedAt, round.Attachments.ToViews(_ => canRemove),
            round.Team is null ? null : TeamSummary.From(round.Team));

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
            rights.CanResubmit, deliverable.ApprovalsAsked, rights.CanAttach,
            deliverable.Team is null ? null : TeamSummary.From(deliverable.Team),
            rights.CanDecline, rights.CanHand, rights.CanRoute, deliverable.IsPending, current.DueDate, TypeId: deliverable.TypeId, Verdicts: deliverable.Verdicts, PullRequest: deliverable.PullRequest is null ? null : PullRequestView.From(deliverable),
            Kind: deliverable.Kind is null ? null : DeliverableKindSummary.From(deliverable.Kind), Link: deliverable.Link);
    }

    private static ReviewRoundView ViewOf(ReviewRound round, bool canRemove) =>
        new(round.Number, PersonSummary.From(round.Author), round.SubmittedAt,
            round.Verdicts.Select(verdict => new VerdictView(PersonSummary.From(verdict.Reviewer), verdict.Kind, verdict.Comment, verdict.At,
                verdict.Kind == Verdict.Approve && verdict.Revision < round.Revision)).ToList(),
            round.Attachments.ToViews(_ => canRemove), round.Revision, round.DueDate,
            round.GitHubReviews.OrderBy(review => review.At).Select(GitHubReviewView.From).ToList(),
            round.IsStartedByGitHub);

    private async Task<(TeamTree Tree, WorkspaceStanding Standing)> ReadDispatchStandingAsync(long personId, bool hasUnrouted, CancellationToken cancellationToken)
    {
        if (!hasUnrouted)
            return (new TeamTree([]), new WorkspaceStanding(false, new Dictionary<long, TeamRole>()));

        return (await db.ReadTeamTreeAsync(cancellationToken), await db.ReadStandingAsync(personId, cancellationToken));
    }

    /// <summary>Who reads a Decision request, whether its answer is late, and the projects the reader may read, whose Recorded decisions "Superseded by" may name.</summary>
    private readonly record struct DecisionReading(ReviewViewer Viewer, bool IsLate, IReadOnlySet<long> ReadableProjectIds);
}
