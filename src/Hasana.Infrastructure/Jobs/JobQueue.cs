using System.Text.Json;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Jobs;

internal sealed class JobQueue(HasanaDbContext db, TimeProvider clock) : IJobQueue
{
    public async Task EnqueueAsync<TJob>(TJob job, CancellationToken cancellationToken) where TJob : notnull
    {
        db.Jobs.Add(new Job
        {
            Type = $"{typeof(TJob).FullName}, {typeof(TJob).Assembly.GetName().Name}",
            Payload = JsonSerializer.Serialize(job),
            RunAt = clock.GetUtcNow(),
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
