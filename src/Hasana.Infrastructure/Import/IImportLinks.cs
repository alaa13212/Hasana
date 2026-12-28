using Hasana.Application.Import;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Import;

/// <summary>Turns the links to Asana tasks and projects in the descriptions and comments of the tasks a load brought in into Mentions, relating the tasks they name.</summary>
internal interface IImportLinks
{
    /// <summary>
    ///     Writes each link to an Asana task or project that Hasana holds, in the descriptions and comments the load with the id <paramref name="loadId" /> brought in and nobody changed since,
    ///     as a Mention of it, and relates two tasks when they may be related, recording nothing in their activity; throws <see cref="ImportEndedException" /> once the load is no
    ///     longer running.
    /// </summary>
    Task LinkAsync(long loadId, CancellationToken cancellationToken);

    /// <summary>
    ///     The links to Asana tasks that Hasana holds still written in the descriptions and comments the load with the id <paramref name="loadId" /> brought in, those people changed
    ///     since among them, which its link step did not make, those between tasks <paramref name="scope" /> may read shown up to <see cref="UnmadeImportLinks.MAX_SHOWN" />, in the order of the tasks.
    /// </summary>
    Task<UnmadeImportLinks> UnmadeAsync(long loadId, ReadScope scope, CancellationToken cancellationToken);
}
