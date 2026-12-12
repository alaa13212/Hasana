using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Jobs;

internal sealed class JobQueue(HasanaDbContext db, TimeProvider clock) : IJobQueue
{
    public Task EnqueueAsync<TJob>(TJob job, CancellationToken cancellationToken) where TJob : notnull =>
        EnqueueAtAsync(job, clock.GetUtcNow(), cancellationToken);

    public async Task EnqueueAtAsync<TJob>(TJob job, DateTimeOffset runAt, CancellationToken cancellationToken) where TJob : notnull
    {
        db.Jobs.Add(new Job
        {
            Type = JobRunner<TJob>.Type,
            Payload = JobRunner<TJob>.Serialize(job),
            RunAt = runAt,
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
