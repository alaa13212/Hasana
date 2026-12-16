using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.GitHub;

internal sealed class PullRequestRefreshHandler(HasanaDbContext db, IPullRequests pulls) : IJobHandler<PullRequestRefresh>
{
    public async Task HandleAsync(PullRequestRefresh job, CancellationToken cancellationToken)
    {
        List<long> ids = await db.PullRequests.Where(pull => pull.Deliverable.Review.TaskId == job.TaskId).Select(pull => pull.Id).ToListAsync(cancellationToken);
        await pulls.RefreshAsync(ids, cancellationToken);
    }
}
