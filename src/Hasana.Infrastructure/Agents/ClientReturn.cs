namespace Hasana.Infrastructure.Agents;

/// <summary>Where a browser goes back to a client: its return address and the state it sent.</summary>
internal readonly record struct ClientReturn(string Address, string? State);
