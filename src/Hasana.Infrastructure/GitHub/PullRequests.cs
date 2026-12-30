using System.Text.RegularExpressions;
using Hasana.Application.Calendar;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.GitHub;
using Hasana.Domain.Inbox;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.GitHub;

internal sealed partial class PullRequests(HasanaDbContext db, IGitHubClient client, IOrganisationSecrets secrets, IWorkChanges changes, ITaskReviews reviews, IReviewFollowUp followUp, INoticeProducer notices, IJobQueue jobs, IChangeActor actor, IWorkingCalendarService calendars, TimeProvider clock) : IPullRequests
{
    /// <summary>How many pull requests one person has GitHub read, to link them or submit them again, within <see cref="READ_WINDOW" />.</summary>
    private const int MAX_READS = 30;

    /// <summary>How old a read is before opening its task reads again.</summary>
    private static readonly TimeSpan STALE_AFTER = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan READ_WINDOW = TimeSpan.FromMinutes(10);

    /// <summary>The time a refusal to link takes, or the least multiple of it that GitHub's answer fits in.</summary>
    private static readonly TimeSpan REFUSAL_STEP = TimeSpan.FromSeconds(2);

    public async Task<IReadOnlyList<PullRequestLink>> RequireLinksAsync(IReadOnlyList<string> urls, CancellationToken cancellationToken)
    {
        if (urls.Count == 0)
            return [];

        GitHubConnection connection = await RequireConnectionAsync(cancellationToken);
        return urls.Select(url => LinkOf(connection, url)).ToList();
    }

    public async Task<IReadOnlyDictionary<PullRequestAddress, PullRequestSnapshot>> ReadForLinkAsync(IReadOnlyCollection<PullRequestAddress> addresses, long readerId, CancellationToken cancellationToken)
    {
        GitHubConnection connection = await RequireConnectionAsync(cancellationToken);
        await TakeReadsAsync(readerId, addresses.Count, cancellationToken);
        long started = clock.GetTimestamp();
        IReadOnlyDictionary<PullRequestAddress, PullRequestRead> reads = await client.ReadAsync(CredentialsOf(connection), addresses, cancellationToken);
        if (addresses.Select(address => reads[address]).FirstOrDefault(read => read.Snapshot is null) is { } unread)
        {
            await Task.Delay(REFUSAL_STEP - new TimeSpan(clock.GetElapsedTime(started).Ticks % REFUSAL_STEP.Ticks), clock, cancellationToken);
            throw new RefusedException(unread.Problem ?? Refusal.GitHubUnreachable);
        }

        return addresses.ToDictionary(address => address, address => reads[address].Snapshot!);
    }

    public async Task<PullRequestRead> ReadAsync(PullRequest pull, long readerId, CancellationToken cancellationToken)
    {
        if (await FindConnectionAsync(cancellationToken) is not { } connection || !connection.Serves(pull.Url))
            return new PullRequestRead(null, Refusal.GitHubNotConnected);

        await TakeReadsAsync(readerId, 1, cancellationToken);
        PullRequestAddress address = new(pull.Owner, pull.Repository, pull.Number);
        return (await client.ReadAsync(CredentialsOf(connection), [address], cancellationToken))[address];
    }

    public async Task<PullRequestReading> ReadingOfAsync(PullRequestSnapshot snapshot, CancellationToken cancellationToken) =>
        new(snapshot, (await FindConnectionAsync(cancellationToken))?.ShouldCountBotReviews ?? false, await calendars.ReadCalendarAsync(clock, cancellationToken));

    public async Task<IReadOnlyList<long>> RefreshAsync(IReadOnlyCollection<long> pullRequestIds, CancellationToken cancellationToken)
    {
        List<TrackedPull> tracked = await db.PullRequests.AsNoTracking()
            .Where(pull => pullRequestIds.Contains(pull.Id) && pull.Deliverable.Review.Task.ClosedAt == null)
            .Select(pull => new TrackedPull(pull.Id, pull.Deliverable.Review.TaskId, pull.Owner, pull.Repository, pull.Number, pull.Url))
            .ToListAsync(cancellationToken);
        if (tracked.Count == 0)
            return [];

        DateTimeOffset asked = clock.GetUtcNow();
        GitHubConnection? connection = await FindConnectionAsync(cancellationToken);
        List<PullRequestAddress> served = tracked.Where(pull => connection?.Serves(pull.Url) == true).Select(pull => pull.Address).ToList();
        IReadOnlyDictionary<PullRequestAddress, PullRequestRead> reads = served.Count > 0
            ? await client.ReadAsync(CredentialsOf(connection!), served, cancellationToken)
            : new Dictionary<PullRequestAddress, PullRequestRead>();
        PullRequestRead unconnected = new(null, Refusal.GitHubNotConnected);
        foreach (IGrouping<long, TrackedPull> task in tracked.GroupBy(pull => pull.TaskId))
        {
            Dictionary<long, PullRequestRead> answered = task
                .Select(pull => (pull.Id, Read: connection?.Serves(pull.Url) == true ? reads[pull.Address] : unconnected))
                .Where(pull => !pull.Read.IsUnanswered)
                .ToDictionary(pull => pull.Id, pull => pull.Read);
            if (answered.Count > 0)
                await changes.ChangeTasksAsync([task.Key], () => TakeOverAsync(new Answers(task.Key, asked, answered), cancellationToken), cancellationToken);
        }

        return tracked.Where(pull => reads.TryGetValue(pull.Address, out PullRequestRead? read) && read.IsFromOutage).Select(pull => pull.Id).ToList();
    }

    public async Task RequestRefreshAsync(long taskId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset staleBefore = now - STALE_AFTER;
        IQueryable<PullRequest> stale = db.PullRequests
            .Where(pull => pull.Deliverable.Review.TaskId == taskId && pull.ReadAt < staleBefore
                           && (pull.State == PullRequestState.Open
                               || (pull.State == PullRequestState.Closed && pull.Deliverable.Review.Task.ClosedAt == null
                                   && pull.Deliverable.Rounds.OrderByDescending(round => round.Number).Take(1).Any(round => round.IsMirrored && round.EndedAt == null)))
                           && (pull.ReadRequestedAt == null || pull.ReadRequestedAt < staleBefore));
        if (!await stale.AnyAsync(cancellationToken))
            return;

        await changes.ChangeTasksAsync([taskId], async () =>
        {
            List<PullRequest> pulls = await stale.ToListAsync(cancellationToken);
            foreach (PullRequest pull in pulls)
                pull.ReadRequestedAt = now;

            if (pulls.Count > 0)
                await jobs.EnqueueAsync(new PullRequestRefresh(taskId), cancellationToken);
        }, cancellationToken);
    }

    public async Task RequestRefreshAfterChangeAsync(long taskId, IReadOnlyList<PullRequest> pulls, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset? last = pulls.Max(pull => pull.ReadRequestedAt);
        if (pulls.Count == 0 || last > now)
            return;

        DateTimeOffset due = last + STALE_AFTER is { } next && next > now ? next : now;
        foreach (PullRequest pull in pulls)
            pull.ReadRequestedAt = due;

        await jobs.EnqueueAtAsync(new PullRequestRefresh(taskId), due, cancellationToken);
    }

    /// <summary>Counts <paramref name="count" /> more reads for the person; refuses when they are too many for the window.</summary>
    private async Task TakeReadsAsync(long readerId, int count, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset over = now - READ_WINDOW;
        int taken = await db.People
            .Where(person => person.Id == readerId
                             && (person.PullRequestReadsSince == null || person.PullRequestReadsSince <= over || person.PullRequestReads + count <= MAX_READS))
            .ExecuteUpdateAsync(update => update
                .SetProperty(person => person.PullRequestReads,
                    person => person.PullRequestReadsSince == null || person.PullRequestReadsSince <= over ? count : person.PullRequestReads + count)
                .SetProperty(person => person.PullRequestReadsSince,
                    person => person.PullRequestReadsSince == null || person.PullRequestReadsSince <= over ? now : person.PullRequestReadsSince), cancellationToken);
        if (taken == 0)
            throw new RefusedException(Refusal.TooManyPullRequestReads);
    }

    /// <summary>Takes over what GitHub answered for the pull requests of one open task, unless something newer was read since.</summary>
    private async Task TakeOverAsync(Answers answers, CancellationToken cancellationToken)
    {
        TaskItem? task = await db.Tasks.Include(item => item.Project).SingleOrDefaultAsync(item => item.Id == answers.TaskId, cancellationToken);
        if (task is null || task.IsClosed)
            return;

        TaskReviewState state = await reviews.FindStateAsync(task, cancellationToken);
        if (state.Work is not { } review)
            return;

        foreach (Deliverable deliverable in review.Deliverables.ToList())
        {
            if (deliverable.PullRequest is not { } pull || !answers.Reads.TryGetValue(pull.Id, out PullRequestRead? read) || pull.ReadAt > answers.AskedAt)
                continue;

            if (read.Snapshot is not { } snapshot)
            {
                review.LoseSight(deliverable);
                continue;
            }

            await TakeOverAsync(new Mirroring(task, state, deliverable, snapshot), cancellationToken);
            // The next pull request reads from the database whether this one ended the pause.
            await changes.SaveSoFarAsync(cancellationToken);
        }
    }

    private async Task TakeOverAsync(Mirroring mirroring, CancellationToken cancellationToken)
    {
        (TaskItem task, TaskReviewState state, Deliverable deliverable, PullRequestSnapshot snapshot) = mirroring;
        actor.ActAs(SystemActor.GITHUB);
        ReviewOutcome before = deliverable.Outcome;
        bool isNewRound = deliverable.CallsForNewRound(snapshot);
        ReviewTransition transition = new ReviewedTask(task, state).Mirror(deliverable, await ReadingOfAsync(snapshot, cancellationToken));
        await followUp.ApplyAsync(task, transition, cancellationToken);
        if (deliverable.IsMirrored && !deliverable.IsOver && (deliverable.Outcome != before || isNewRound) && KindOf(deliverable.Outcome) is { } kind)
        {
            bool isJustRejected = transition.Status == WorkStatus.ReviewRejected && transition.PreviousStatus != WorkStatus.ReviewRejected;
            await notices.ProducePullRequestAsync(task, new PullRequestNotice(kind, deliverable.CurrentRound.AuthorId, isJustRejected ? task.RequesterId : null), cancellationToken);
        }
    }

    private async Task<GitHubConnection> RequireConnectionAsync(CancellationToken cancellationToken) =>
        await FindConnectionAsync(cancellationToken) ?? throw new RefusedException(Refusal.GitHubNotConnected);

    private Task<GitHubConnection?> FindConnectionAsync(CancellationToken cancellationToken) =>
        db.GitHubConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    private GitHubCredentials CredentialsOf(GitHubConnection connection) => new(connection.ServerAddress, connection.AppId, secrets.Decrypt(connection.PrivateKey, SecretPlace.GITHUB_PRIVATE_KEY));

    private static PullRequestLink LinkOf(GitHubConnection connection, string url)
    {
        Uri server = new(connection.ServerAddress);
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? typed) || !string.Equals(typed.Host, server.Host, StringComparison.OrdinalIgnoreCase)
                                                                      || PullRequestPath().Match(typed.AbsolutePath) is not { Success: true } path
                                                                      || !int.TryParse(path.Groups["number"].Value, out int number))
            throw new RefusedException(Refusal.InvalidPullRequestAddress);

        string owner = path.Groups["owner"].Value;
        string repository = path.Groups["repository"].Value;
        PullRequestAddress address = new(owner.ToLowerInvariant(), repository.ToLowerInvariant(), number);
        return new PullRequestLink(address, $"{connection.ServerAddress}/{owner}/{repository}/pull/{number.ToInvariantString()}");
    }

    private static NoticeKind? KindOf(ReviewOutcome outcome) => outcome switch
    {
        ReviewOutcome.Approved => NoticeKind.PullRequestApproved,
        ReviewOutcome.ChangesRequested => NoticeKind.PullRequestChangesRequested,
        ReviewOutcome.Rejected => NoticeKind.PullRequestClosed,
        _ => null,
    };

    [GeneratedRegex("^/(?<owner>[A-Za-z0-9_.-]{1,100})/(?<repository>[A-Za-z0-9_.-]{1,100})/pull/(?<number>[0-9]{1,9})(/|$)")]
    private static partial Regex PullRequestPath();

    private readonly record struct Answers(long TaskId, DateTimeOffset AskedAt, IReadOnlyDictionary<long, PullRequestRead> Reads);

    private readonly record struct Mirroring(TaskItem Task, TaskReviewState Reviews, Deliverable Deliverable, PullRequestSnapshot Snapshot);

    private readonly record struct TrackedPull(long Id, long TaskId, string Owner, string Repository, int Number, string Url)
    {
        public PullRequestAddress Address => new(Owner, Repository, Number);
    }
}
