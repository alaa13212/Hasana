using Hasana.Domain.Import;
using Hasana.Infrastructure.Jobs;

namespace Hasana.Infrastructure.Import;

/// <summary>Moves a load of the Raw crawl through its projects and portfolios and ends it.</summary>
internal interface IImportProgress
{
    /// <summary>How many times the link step of a load is tried: as often as its job.</summary>
    const int LINK_TRIES = JobLeases.MAX_ATTEMPTS;

    /// <summary>What the slice <paramref name="job" /> is to do; null when it is no longer the one slice the running load waits for.</summary>
    Task<ImportStep?> NextAsync(ImportSlice job, CancellationToken cancellationToken);

    /// <summary>Records that the project or portfolio of <paramref name="step" /> is in and queues the slice after it.</summary>
    Task DoneAsync(ImportStep step, CancellationToken cancellationToken);

    /// <summary>Ends the running load with the id <paramref name="loadId" /> in <paramref name="state" />: a finished one tells the workspace admins, and one that fails or stops first removes everything it added.</summary>
    Task EndAsync(long loadId, ImportLoadState state, CancellationToken cancellationToken);

    /// <summary>
    ///     Counts a failure of the link step of the running load with the id <paramref name="loadId" />; once the step has failed <see cref="LINK_TRIES" /> times, ends the load failed,
    ///     keeping what it added, tells the workspace admins and returns true. Throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task<bool> FailLinkingAsync(long loadId, CancellationToken cancellationToken);
}
