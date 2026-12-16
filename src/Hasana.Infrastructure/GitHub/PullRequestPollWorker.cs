using Hasana.Domain.GitHub;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.GitHub;

/// <summary>Reads the open pull requests GitHub decides about again every half hour, for deliveries that never came.</summary>
internal sealed class PullRequestPollWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<PullRequestPollWorker> logger) : PeriodicWorkerBase(scopes, clock, logger)
{
    /// <summary>How old a read is when the next check reads again.</summary>
    private static readonly TimeSpan READ_AGE = TimeSpan.FromMinutes(29);

    private readonly TimeProvider _clock = clock;

    protected override async Task CheckAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        HasanaDbContext db = services.GetRequiredService<HasanaDbContext>();
        DateTimeOffset readBefore = _clock.GetUtcNow() - READ_AGE;
        List<long> ids = await db.PullRequests
            .Where(pull => pull.State == PullRequestState.Open && pull.ReadAt <= readBefore && pull.Deliverable.Review.Task.ClosedAt == null
                           && pull.Deliverable.Rounds.OrderByDescending(round => round.Number).Take(1).Any(round => round.IsMirrored && round.EndedAt == null))
            .Select(pull => pull.Id)
            .ToListAsync(cancellationToken);
        if (ids.Count > 0)
            await services.GetRequiredService<IPullRequests>().RefreshAsync(ids, cancellationToken);
    }
}
