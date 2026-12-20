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
    string PersonName,
    string? FaultyRequestAddress = null)
{
    /// <summary>What the consent page shows of <paramref name="client" /> returning to <paramref name="returnAddress" />, before the organisation and person are named.</summary>
    public static ConsentView From(AgentClient client, string returnAddress) =>
        new(client.Name, client.Host, returnAddress, RedirectAddress.IsLoopback(returnAddress), string.Empty, string.Empty);
}
