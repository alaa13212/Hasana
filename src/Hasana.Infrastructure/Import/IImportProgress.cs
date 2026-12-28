using Hasana.Domain.Import;
using Hasana.Infrastructure.Jobs;

namespace Hasana.Infrastructure.Import;

/// <summary>Moves a load of the Raw crawl through its steps and ends it.</summary>
internal interface IImportProgress
{
    /// <summary>How many times the joining step and the link step of a load are each tried: as often as its job.</summary>
    const int STEP_TRIES = JobLeases.MAX_ATTEMPTS;

    /// <summary>What the slice <paramref name="job" /> is to do; null when it is no longer the one slice the running load waits for.</summary>
    Task<ImportStep?> NextAsync(ImportSlice job, CancellationToken cancellationToken);

    /// <summary>Records that <paramref name="step" /> is done and queues the slice after it.</summary>
    Task DoneAsync(ImportStep step, CancellationToken cancellationToken);

    /// <summary>Ends the running load with the id <paramref name="loadId" /> in <paramref name="state" />: a finished one tells the workspace admins and has its Import report say what is left out of all the status updates and goals it brought in, and one that fails or stops first removes everything it added. However it ends, the photos of the Raw crawl are then queued for their people.</summary>
    Task EndAsync(long loadId, ImportLoadState state, CancellationToken cancellationToken);

    /// <summary>
    ///     Counts a failure of <paramref name="step" /> and answers whether that ended the load: a joining or link step does once it has failed <see cref="STEP_TRIES" /> times, any other at once.
    ///     The load then ends failed and the workspace admins are told; it keeps what it added only when the link step failed, its Import report then telling of what is left out as a finished one's. The photos are queued as <see cref="EndAsync" /> does.
    ///     Throws <see cref="ImportEndedException" /> once the load is no longer running.
    /// </summary>
    Task<bool> FailAsync(ImportStep step, CancellationToken cancellationToken);
}
