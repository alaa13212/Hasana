using Hasana.Domain.Jobs;

namespace Hasana.Infrastructure.Jobs;

/// <summary>Claims due jobs for a worker for a limited time and records how each claimed job ended.</summary>
internal interface IJobLeases
{
    /// <summary>The next due job of the lane, now claimed by this worker, or null when none is due.</summary>
    Task<Job?> ClaimNextAsync(JobLane lane, CancellationToken cancellationToken);

    /// <summary>Extends the claim of a job that is still running.</summary>
    Task RenewAsync(Job claimed);

    /// <summary>Removes a claimed job that succeeded.</summary>
    Task CompleteAsync(Job claimed);

    /// <summary>Schedules a retry of a claimed job that threw, or marks it failed on its last attempt.</summary>
    Task RecordFailureAsync(Job claimed, Exception exception);

    /// <summary>Returns a claimed job that this worker stopped running to the queue, uncounted.</summary>
    Task ReleaseAsync(Job claimed);
}
