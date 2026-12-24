namespace Hasana.Infrastructure.Push;

/// <summary>The key pair as Base64URL text, ready to sign with.</summary>
internal sealed record PushSigningKeys(string PublicKey, string PrivateKey);
