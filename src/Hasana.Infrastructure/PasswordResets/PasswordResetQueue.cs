using System.Text.Json;
using Hasana.Application.Jobs;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.PasswordResets;

internal sealed class PasswordResetQueue(HasanaDbContext db, IJobQueue jobs) : IPasswordResetQueue
{
    public Task EnqueueAsync(SendPasswordReset request, DateTimeOffset runAt, CancellationToken cancellationToken)
    {
        IQueryable<Job> waiting = RequestsFor(request.Email).Where(job => job.LeasedUntil == null);
        return db.ChangeHoldingResetRequestsAsync(request.Email, async () =>
        {
            List<Job> replaced = await waiting.AsNoTracking().ToListAsync(cancellationToken);
            await waiting.ExecuteDeleteAsync(cancellationToken);
            DateTimeOffset askedAt = replaced.Select(job => JobRunner<SendPasswordReset>.Deserialize(job.Payload).AskedAt).Append(request.AskedAt).Max();
            await jobs.EnqueueAtAsync(request with { AskedAt = askedAt }, replaced.Select(job => job.RunAt).Append(runAt).Min(), cancellationToken);
        });
    }

    public Task RemoveAllAsync(string email, CancellationToken cancellationToken) =>
        db.ChangeHoldingResetRequestsAsync(email, () => RequestsFor(email).ExecuteDeleteAsync(cancellationToken));

    /// <summary>The requests for the normalised <paramref name="email" /> that wait or are running.</summary>
    private IQueryable<Job> RequestsFor(string email)
    {
        string sameEmail = JsonSerializer.Serialize(new Dictionary<string, string> { [nameof(SendPasswordReset.Email)] = email });
        return db.Jobs.Where(job => job.Type == EF.Constant(JobRunner<SendPasswordReset>.Type) && job.FailedAt == null && EF.Functions.JsonContains(job.Payload, sameEmail));
    }
}
