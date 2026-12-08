using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Jobs;

/// <summary>
///     Runs queued jobs one at a time. Each job is claimed with a row lock held in a transaction until it finishes, so
///     several workers never run the same job, and a worker that dies mid-job releases it for another to run.
/// </summary>
// ponytail: one job at a time, polled; run several loops or add LISTEN/NOTIFY if throughput or latency matters.
internal sealed class JobWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<JobWorker> logger) : BackgroundService
{
    private const int MAX_ATTEMPTS = 5;
    private static readonly TimeSpan POLL_INTERVAL = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            while (true)
            {
                if (!await TryRunNextAsync(stoppingToken))
                    await Task.Delay(POLL_INTERVAL, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down; a job cut short stays queued because its transaction rolled back.
        }
    }

    private async Task<bool> TryRunNextAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await RunNextAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Job worker could not reach the job queue; retrying in {Interval}", POLL_INTERVAL);
            return false;
        }
    }

    private async Task<bool> RunNextAsync(CancellationToken cancellationToken)
    {
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        HasanaDbContext db = scope.ServiceProvider.GetRequiredService<HasanaDbContext>();
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        Job? job = await db.Jobs
            .FromSql($"SELECT * FROM jobs WHERE failed_at IS NULL AND run_at <= {now} ORDER BY run_at, id LIMIT 1 FOR UPDATE SKIP LOCKED")
            .AsNoTracking()
            .SingleOrDefaultAsync(cancellationToken);
        if (job is null)
            return false;

        try
        {
            await HandleAsync(scope.ServiceProvider, job, cancellationToken);
            await db.Jobs.Where(queued => queued.Id == job.Id).ExecuteDeleteAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            await RecordFailureAsync(db, job, exception);
        }

        return true;
    }

    private static async Task HandleAsync(IServiceProvider services, Job job, CancellationToken cancellationToken)
    {
        Type jobType = Type.GetType(job.Type, throwOnError: true)!;
        Type handlerType = typeof(IJobHandler<>).MakeGenericType(jobType);
        object handler = services.GetRequiredService(handlerType);
        object payload = JsonSerializer.Deserialize(job.Payload, jobType)!;
        try
        {
            await (Task)handlerType.GetMethod(nameof(IJobHandler<>.HandleAsync))!.Invoke(handler, [payload, cancellationToken])!;
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(exception.InnerException);
        }
    }

    private async Task RecordFailureAsync(HasanaDbContext db, Job job, Exception exception)
    {
        int attempts = job.Attempts + 1;
        DateTimeOffset now = clock.GetUtcNow();
        bool hasGivenUp = attempts >= MAX_ATTEMPTS;
        logger.LogError(exception, "Job {JobId} of type {JobType} failed on attempt {Attempt} of {MaxAttempts}",
            job.Id, job.Type, attempts, MAX_ATTEMPTS);

        // Square backoff: 1, 4, 9, 16 minutes.
        await db.Jobs.Where(queued => queued.Id == job.Id).ExecuteUpdateAsync(setters => setters
            .SetProperty(queued => queued.Attempts, attempts)
            .SetProperty(queued => queued.LastError, exception.ToString())
            .SetProperty(queued => queued.RunAt, now.AddMinutes(attempts * attempts))
            .SetProperty(queued => queued.FailedAt, hasGivenUp ? now : null), CancellationToken.None);
    }
}
