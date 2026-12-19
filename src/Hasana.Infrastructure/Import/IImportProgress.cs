using Hasana.Domain.Import;

namespace Hasana.Infrastructure.Import;

/// <summary>Moves a load of the Raw crawl through its projects and ends it.</summary>
internal interface IImportProgress
{
    /// <summary>What the slice <paramref name="job" /> is to do; null when it is no longer the one slice the running load waits for.</summary>
    Task<ImportStep?> NextAsync(ImportSlice job, CancellationToken cancellationToken);

    /// <summary>Records that the project of <paramref name="step" /> is in and queues the slice after it.</summary>
    Task DoneAsync(ImportStep step, CancellationToken cancellationToken);

    /// <summary>Ends the running load with the id <paramref name="loadId" /> in <paramref name="state" />: a finished one tells the workspace admins, and one that fails or stops first removes everything it added.</summary>
    Task EndAsync(long loadId, ImportLoadState state, CancellationToken cancellationToken);
}
