using Hasana.Domain.Agents;

namespace Hasana.Application.Agents;

/// <summary>
///     What the consent page shows; the client's name is unchecked, and a faulty request carries the address that tells the client.
/// </summary>
public sealed record ConsentView(
    string ClientName,
    string? ClientHost,
    string ReturnAddress,
    bool IsReturnToThisComputer,
    string OrganisationName,
    long PersonId,
    string PersonName,
    string? FaultyRequestAddress = null)
{
    /// <summary>What the consent page shows of <paramref name="client" /> with what <paramref name="readout" /> read beside its request.</summary>
    public static ConsentView From(AgentClient client, ConsentReadout readout) =>
        new(client.Name, client.Host, readout.ReturnAddress, RedirectAddress.IsOnThisComputer(readout.ReturnAddress), readout.OrganisationName, readout.PersonId, readout.PersonName,
            readout.FaultyRequestAddress);
}
