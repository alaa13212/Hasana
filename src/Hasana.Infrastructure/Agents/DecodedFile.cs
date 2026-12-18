namespace Hasana.Infrastructure.Agents;

/// <summary>A file an agent sent, decoded.</summary>
internal sealed record DecodedFile(string Name, byte[] Content);
