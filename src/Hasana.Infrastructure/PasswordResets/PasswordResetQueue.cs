using System.Text.Json;
using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.PasswordResets;

internal sealed class PasswordResetQueue(HasanaDbContext db, IJobQueue jobs, TimeProvider clock) : IPasswordResetQueue
{
    public Task EnqueueAsync(SendPasswordReset request, DateTimeOffset runAt, CancellationToken cancellationToken)
    {
        IQueryable<Job> waiting = WaitingFor(request.Email);
        return db.ChangeHoldingResetRequestsAsync(request.Email, async () =>
        {
            List<Job> replaced = await waiting.AsNoTracking().ToListAsync(cancellationToken);
            await waiting.ExecuteDeleteAsync(cancellationToken);
            DateTimeOffset askedAt = replaced.Select(AskedAtOf).Append(request.AskedAt).Max();
            await jobs.EnqueueAtAsync(request with { AskedAt = askedAt }, replaced.Select(job => job.RunAt).Append(runAt).Min(), cancellationToken);
        });
    }

    public Task HastenAsync(string email, CancellationToken cancellationToken) =>
        db.ChangeHoldingResetRequestsAsync(email, () =>
        {
            DateTimeOffset now = clock.GetUtcNow();
            return WaitingFor(email).Where(job => job.RunAt > now).ExecuteUpdateAsync(update => update.SetProperty(job => job.RunAt, now), cancellationToken);
        });

    public Task RemoveAsync(string email, DateTimeOffset askedUntil, CancellationToken cancellationToken) =>
        db.ChangeHoldingResetRequestsAsync(email, async () =>
        {
            List<Job> requests = await RequestsFor(email).AsNoTracking().ToListAsync(cancellationToken);
            long[] ids = requests.Where(job => AskedAtOf(job) <= askedUntil).Select(job => job.Id).ToArray();
            await db.Jobs.Where(job => ids.Contains(job.Id)).ExecuteDeleteAsync(cancellationToken);
        });

    private static DateTimeOffset AskedAtOf(Job request) => JobRunner<SendPasswordReset>.Deserialize(request.Payload).AskedAt;

    /// <summary>The request for the normalised <paramref name="email" /> that no worker has claimed.</summary>
    private IQueryable<Job> WaitingFor(string email) => RequestsFor(email).Where(job => job.LeasedUntil == null);

    /// <summary>The requests for the normalised <paramref name="email" /> that wait or are running.</summary>
    private IQueryable<Job> RequestsFor(string email)
    {
        string sameEmail = JsonSerializer.Serialize(new Dictionary<string, string> { [nameof(SendPasswordReset.Email)] = email });
        return db.Jobs.Where(job => job.Type == EF.Constant(JobRunner<SendPasswordReset>.Type) && job.FailedAt == null && EF.Functions.JsonContains(job.Payload, sameEmail));
    }
}
