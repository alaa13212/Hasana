using Hasana.Domain.GitHub;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.GitHub;

/// <summary>Reads the unmerged pull requests GitHub decides about again every half hour, and at the next check when GitHub was down.</summary>
internal sealed class PullRequestPollWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PullRequestPollWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    /// <summary>How old a read, or an ask that left a pull request unread while GitHub was up, is when the next check reads again.</summary>
    private static readonly TimeSpan READ_AGE = TimeSpan.FromMinutes(29);

    private readonly TimeProvider _clock = clock;

    /// <summary>When a check last asked for each pull request, by its id, within <see cref="READ_AGE" />, without the asks made while GitHub was down.</summary>
    private Dictionary<long, DateTimeOffset> _askedAt = new();

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        DateTimeOffset now = _clock.GetUtcNow();
        DateTimeOffset readBefore = now - READ_AGE;
        _askedAt = _askedAt.Where(asked => asked.Value > readBefore).ToDictionary();
        List<long> ids = await db.PullRequests
            .Where(pull => pull.State != PullRequestState.Merged && pull.ReadAt <= readBefore && pull.Deliverable.Review.Task.ClosedAt == null
                           && pull.Deliverable.Rounds.OrderByDescending(round => round.Number).Take(1).Any(round => round.IsMirrored && round.EndedAt == null))
            .Select(pull => pull.Id)
            .ToListAsync(cancellationToken);
        ids.RemoveAll(_askedAt.ContainsKey);
        if (ids.Count == 0)
            return;

        IReadOnlyList<long> unanswered = await services.GetRequiredService<IPullRequests>().RefreshAsync(ids, cancellationToken);
        foreach (long id in ids.Except(unanswered))
            _askedAt[id] = now;
    }
}
