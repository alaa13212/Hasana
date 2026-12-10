using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Jobs;

internal sealed class JobQueue(HasanaDbContext db, TimeProvider clock) : IJobQueue
{
    public async Task EnqueueAsync<TJob>(TJob job, CancellationToken cancellationToken) where TJob : notnull
    {
        db.Jobs.Add(new Job
        {
            Type = JobRunner<TJob>.Type,
            Payload = JobRunner<TJob>.Serialize(job),
            RunAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
