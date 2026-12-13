using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Agents;

/// <summary>Reads client metadata documents from the addresses clients name themselves by.</summary>
internal interface IClientMetadataReader
{
    /// <summary>
    ///     The document at <paramref name="address" />; refuses with <see cref="Refusal.UnreadableClientMetadata" /> when the
    ///     address is not one of a public host, or does not answer with a document that names it.
    /// </summary>
    Task<ClientMetadata> ReadAsync(string address, CancellationToken cancellationToken);
}
