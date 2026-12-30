namespace Hasana.Application.Agents;

/// <summary>What is read beside an agent client's request to show its consent page.</summary>
/// <param name="ReturnAddress">Where the client asked to be sent back to.</param>
/// <param name="FaultyRequestAddress">The address that tells the client its request is faulty, or null when it is not.</param>
public readonly record struct ConsentReadout(string ReturnAddress, string OrganisationName, long PersonId, string PersonName, string? FaultyRequestAddress);
