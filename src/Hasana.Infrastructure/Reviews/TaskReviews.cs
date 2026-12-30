using Hasana.Application.Calendar;
using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reviews;

internal sealed class TaskReviews(HasanaDbContext db, ICurrentSession session, IVisibility visibility, ITaskReviewers reviewers, IWorkingCalendarService calendars, IReviewTypes types, IRichText richText, TimeProvider clock) : ITaskReviews
{
    /// <summary>The Work reviews with their deliverables, reviewers, rounds and verdicts.</summary>
    private IQueryable<WorkReview> WholeReviews => db.WorkReviews
        .Include(review => review.Deliverables.OrderBy(deliverable => deliverable.Id)).ThenInclude(deliverable => deliverable.Reviewers).ThenInclude(reviewer => reviewer.Person)
        .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Verdicts)
        .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Attachments)
        .Include(review => review.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Asks)
        .AsSplitQuery();

    /// <summary>The Decision requests with their rounds, the first asked first.</summary>
    private IQueryable<DecisionRequest> WholeDecisions => db.DecisionRequests
        .Include(decision => decision.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Options.OrderBy(option => option.Position))
        .Include(decision => decision.Rounds).ThenInclude(round => round.Asks)
        .Include(decision => decision.Rounds).ThenInclude(round => round.Decider)
        .OrderBy(decision => decision.Id)
        .AsSplitQuery();

    public Task<WorkReview?> FindAsync(long taskId, CancellationToken cancellationToken) =>
        WholeReviews.SingleOrDefaultAsync(review => review.TaskId == taskId, cancellationToken);

    public async Task<TaskReviewState> FindStateAsync(TaskItem task, CancellationToken cancellationToken) =>
        (await FindStatesAsync([task], cancellationToken))[task.Id] with { Return = await types.ReadReturnAsync(task, cancellationToken) };

    public Task<IReadOnlyDictionary<long, TaskReviewState>> FindStatesAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken) =>
        StatesOfAsync(tasks, new ReviewSource(WholeReviews, WholeDecisions), cancellationToken);

    public Task<IReadOnlyDictionary<long, TaskReviewState>> ReadStatesAsync(IReadOnlyCollection<TaskItem> tasks, CancellationToken cancellationToken) =>
        StatesOfAsync(tasks, new ReviewSource(WholeReviews.AsNoTrackingWithIdentityResolution(), WholeDecisions.AsNoTrackingWithIdentityResolution()), cancellationToken);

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
        IReadOnlySet<long> readableProjectIds = decisions.Exists(decision => decision.SupersededBy.Count > 0)
            ? await db.ReadableSupersedingProjectsAsync(await visibility.GetScopeAsync(cancellationToken), decisions, cancellationToken)
            : new HashSet<long>();
        bool isBarred = decisions.Exists(decision => decision.IsWaiting && decision.CurrentRound.DeciderId == viewerId) && await reviewers.FindBarAsync(task, viewerId, cancellationToken) is not null;
        ReviewViewer viewer = new(viewerId, canChange, task.IsClosed, IsBarredFromReview: isBarred);
        ReviewTexts texts = await ReadTextsAsync(decisions.SelectMany(decision => decision.Rounds).SelectMany(round => new[] { round.Context, round.Answer }), canChange, cancellationToken);
        return decisions.Select(decision =>
        {
            bool canRoute = decision.CurrentRound.TeamId is { } teamId && tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch);
            return DecisionRequestView.From(decision, new DecisionReading(new ReviewReading(viewer with { CanRoute = canRoute }, today, texts), readableProjectIds));
        }).ToList();
    }

    public async Task<WorkReviewView?> ReadAsync(TaskItem task, bool canChange, CancellationToken cancellationToken)
    {
        WorkReview? review = await db.WorkReviews.AsNoTrackingWithIdentityResolution()
            .Include(item => item.Deliverables.OrderBy(deliverable => deliverable.Id)).ThenInclude(deliverable => deliverable.Team)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Reviewers).ThenInclude(reviewer => reviewer.Person)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Reviewers).ThenInclude(reviewer => reviewer.StandsInFor)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds.OrderBy(round => round.Number)).ThenInclude(round => round.Author)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Verdicts.OrderBy(verdict => verdict.Id)).ThenInclude(verdict => verdict.Reviewer)
            .Include(item => item.Deliverables).ThenInclude(deliverable => deliverable.Rounds).ThenInclude(round => round.Attachments).ThenInclude(attachment => attachment.AddedBy)
            .AsSplitQuery()
            .SingleOrDefaultAsync(item => item.TaskId == task.Id, cancellationToken);
        if (review is null)
            return null;

        long viewerId = session.RequirePersonId();
        bool isBarred = review.Deliverables.Any(deliverable => deliverable.IsReviewer(viewerId)) && await reviewers.FindBarAsync(task, viewerId, cancellationToken) is not null;
        ReviewViewer viewer = new(viewerId, canChange, task.IsClosed, IsClosedByReview: review.IsClosing(task.Status), IsBarredFromReview: isBarred);
        WorkReviewRights rights = review.RightsFor(viewer);
        (TeamTree tree, WorkspaceStanding standing) = await ReadDispatchStandingAsync(viewerId, review.Deliverables.Any(d => d.TeamId is not null), cancellationToken);
        DateOnly today = (await calendars.ReadCalendarAsync(clock, cancellationToken)).Today;
        ReviewTexts texts = await ReadTextsAsync(review.Deliverables.SelectMany(deliverable => deliverable.Rounds).SelectMany(round => round.Verdicts).Select(verdict => verdict.Comment), canEdit: false, cancellationToken);
        HashSet<long> drafted = await ReadDraftedAsync(review.Id, cancellationToken);
        List<DeliverableView> deliverables = review.Deliverables.Select(deliverable =>
        {
            bool canRoute = deliverable.TeamId is { } teamId && tree.RightsIn(teamId, standing).Has(TeamRight.Dispatch);
            return DeliverableView.From(deliverable, new ReviewReading(viewer with { CanRoute = canRoute }, today, texts) { HasDraft = drafted.Contains(deliverable.Id) });
        }).ToList();
        bool shouldCount = task.Project.ShouldCountStaleApprovals && review.ReturnedAt is null;
        return WorkReviewView.From(review, new WorkReviewReadout(rights, deliverables, await ReadUnableAsync(task, review, cancellationToken), shouldCount));
    }

    /// <summary>The Required reviewers, by name, whom a deliverable of <paramref name="review" /> that waits goes without; none once <paramref name="task" /> is closed.</summary>
    private async Task<IReadOnlyList<PersonSummary>> ReadUnableAsync(TaskItem task, WorkReview review, CancellationToken cancellationToken)
    {
        List<Deliverable> open = review.Deliverables.Where(deliverable => deliverable is { IsOptional: false, IsMirrored: false, PullRequest: null }).ToList();
        if (task.IsClosed || open.Count == 0)
            return [];

        ReviewRequirement requirement = await reviewers.ReadRequirementAsync(task, cancellationToken);
        long[] unable = open.SelectMany(deliverable => requirement.UnableOn(deliverable, deliverable.CurrentRound.AuthorId).Where(id => !deliverable.IsReviewer(id))).Distinct().ToArray();
        return unable.Length == 0 ? [] : PersonSummary.ByName(await db.People.AsNoTracking().Where(person => unable.Contains(person.Id)).ToListAsync(cancellationToken));
    }

    private static async Task<IReadOnlyDictionary<long, TaskReviewState>> StatesOfAsync(IReadOnlyCollection<TaskItem> tasks, ReviewSource source, CancellationToken cancellationToken)
    {
        long[] ids = tasks.Select(task => task.Id).ToArray();
        Dictionary<long, WorkReview> reviews = await source.Reviews.Where(review => ids.Contains(review.TaskId)).ToDictionaryAsync(review => review.TaskId, cancellationToken);
        ILookup<long, DecisionRequest> decisions = (await source.Decisions.Where(decision => ids.Contains(decision.TaskId)).ToListAsync(cancellationToken)).ToLookup(decision => decision.TaskId);
        return tasks.ToDictionary(task => task.Id, task => new TaskReviewState(reviews.GetValueOrDefault(task.Id), decisions[task.Id].ToList(), task.Project.ShouldCompleteOnApproval));
    }

    /// <summary>Each of <paramref name="stored" /> as the reader sees it and, when <paramref name="canEdit" />, edits it.</summary>
    private async Task<ReviewTexts> ReadTextsAsync(IEnumerable<string> stored, bool canEdit, CancellationToken cancellationToken)
    {
        List<string> texts = stored.Where(text => text.Length > 0).Distinct().ToList();
        List<(string Stored, ShownText Shown)> shown = texts.Zip(await richText.ShowAllAsync(texts, canEdit, cancellationToken)).ToList();
        return new ReviewTexts(shown.ToDictionary(text => text.Stored, text => text.Shown.Html), shown.ToDictionary(text => text.Stored, text => text.Shown.Markdown));
    }

    /// <summary>The ids of the deliverables of the Work review that the caller keeps drafts of Verdicts on; none for an agent.</summary>
    private async Task<HashSet<long>> ReadDraftedAsync(long reviewId, CancellationToken cancellationToken)
    {
        if (session.IsAgent)
            return [];

        long me = session.RequirePersonId();
        return await db.Drafts.Where(draft => draft.AuthorId == me && draft.Deliverable!.ReviewId == reviewId).Select(draft => draft.DeliverableId!.Value).ToHashSetAsync(cancellationToken);
    }

    private async Task<(TeamTree Tree, WorkspaceStanding Standing)> ReadDispatchStandingAsync(long personId, bool hasUnrouted, CancellationToken cancellationToken)
    {
        if (!hasUnrouted)
            return (new TeamTree([]), new WorkspaceStanding(false, new Dictionary<long, TeamRole>()));

        return (await db.ReadTeamTreeAsync(cancellationToken), await db.ReadStandingAsync(personId, cancellationToken));
    }

    /// <summary>The Work reviews and the Decision requests to read tasks' states from.</summary>
    private readonly record struct ReviewSource(IQueryable<WorkReview> Reviews, IQueryable<DecisionRequest> Decisions);
}
