namespace Hasana.Infrastructure.Push;

/// <summary>The key pair as Base64URL text, ready to sign with, and the address push services are told, if any.</summary>
internal sealed record PushSigningKeys(string PublicKey, string PrivateKey, string? Contact);
