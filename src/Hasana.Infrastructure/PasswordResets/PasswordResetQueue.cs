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
        string sameEmail = JsonSerializer.Serialize(new Dictionary<string, string> { [nameof(SendPasswordReset.Email)] = request.Email });
        IQueryable<Job> waiting = db.Jobs.Where(job => job.Type == JobRunner<SendPasswordReset>.Type && job.LeasedUntil == null && job.FailedAt == null
                                                       && EF.Functions.JsonContains(job.Payload, sameEmail));
        return db.ChangeHoldingResetRequestsAsync(request.Email, async () =>
        {
            DateTimeOffset? place = await waiting.MinAsync(job => (DateTimeOffset?)job.RunAt, cancellationToken);
            await waiting.ExecuteDeleteAsync(cancellationToken);
            await jobs.EnqueueAtAsync(request, place ?? runAt, cancellationToken);
        });
    }
}
