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
    string? FaultyRequestAddress = null);
