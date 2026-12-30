using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Jobs;

internal sealed class JobQueue(HasanaDbContext db, TimeProvider clock) : IJobQueue
{
    public Task EnqueueAsync<TJob>(TJob job, CancellationToken cancellationToken) where TJob : notnull =>
        EnqueueAtAsync(job, clock.GetUtcNow(), cancellationToken);

    public void EnqueueOnSave<TJob>(TJob job) where TJob : notnull => db.Jobs.Add(ToRow(job, clock.GetUtcNow()));

    public Task EnqueueAllAsync<TJob>(IEnumerable<TJob> queued, CancellationToken cancellationToken) where TJob : notnull
    {
        DateTimeOffset now = clock.GetUtcNow();
        db.Jobs.AddRange(queued.Select(job => ToRow(job, now)));
        return db.SaveChangesAsync(cancellationToken);
    }

    public Task EnqueueAtAsync<TJob>(TJob job, DateTimeOffset runAt, CancellationToken cancellationToken) where TJob : notnull
    {
        db.Jobs.Add(ToRow(job, runAt));
        return db.SaveChangesAsync(cancellationToken);
    }

    private static Job ToRow<TJob>(TJob job, DateTimeOffset runAt) where TJob : notnull => new()
    {
        Type = JobRunner<TJob>.Type,
        Payload = JobRunner<TJob>.Serialize(job),
        RunAt = runAt,
    };
}
