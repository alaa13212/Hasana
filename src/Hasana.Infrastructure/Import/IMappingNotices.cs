using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Import;

/// <summary>Keeps the Inbox notices about the rows of the Asana project mapping true to the rows, inside the transaction that changes them; the caller saves.</summary>
internal interface IMappingNotices
{
    /// <summary>
    ///     Gives each signer one notice that says how many rows await their sign-off, and takes it from a signer none await; removes the notices of rows no longer
    ///     sent back. The rows must be saved. <paramref name="actorId" /> is told only when <paramref name="isActorTold" />.
    /// </summary>
    Task SyncAsync(long actorId, bool isActorTold, CancellationToken cancellationToken);

    /// <summary>Tells the workspace admins, apart from the signer, that the signer sent a row back, in place of the notice they had of its earlier sending back.</summary>
    Task TellSentBackAsync(MappingSentBack sentBack, CancellationToken cancellationToken);
}
