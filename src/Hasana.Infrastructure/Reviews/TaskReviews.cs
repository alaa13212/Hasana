using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviews(HasanaDbContext db, ICurrentSession session, IWorkingCalendarService calendars, IReviewTypes types, TimeProvider clock) : ITaskReviews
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
        return decisions.Select(decision =>
        {
            bool canRoute = decision.CurrentRound.TeamId is { } teamId && tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch);
            bool isLate = !task.IsClosed && decision.IsAnswerLate(today);
            return DecisionRequestView.From(decision, new ReviewViewer(viewerId, canChange, task.IsClosed, canRoute)) with { IsLate = isLate };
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
            return DeliverableView.From(deliverable, viewer with { CanRoute = canRoute }) with { IsLate = isLate };
        }).ToList();
        return WorkReviewView.From(review, rights) with { Deliverables = deliverables };
    }

    private async Task<(TeamTree Tree, WorkspaceStanding Standing)> ReadDispatchStandingAsync(long personId, bool hasUnrouted, CancellationToken cancellationToken)
    {
        if (!hasUnrouted)
            return (new TeamTree([]), new WorkspaceStanding(false, new Dictionary<long, TeamRole>()));

        return (await db.ReadTeamTreeAsync(cancellationToken), await db.ReadStandingAsync(personId, cancellationToken));
    }
}
