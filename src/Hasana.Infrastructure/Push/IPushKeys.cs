namespace Hasana.Infrastructure.Push;

/// <summary>The key pair Hasana names itself to push services with, which it makes on first use and keeps encrypted.</summary>
internal interface IPushKeys
{
    /// <summary>The public key browsers turn push on with, of a new pair when there is none or its private key can no longer be read; null when the install has no secret key.</summary>
    Task<string?> ReadPublicKeyAsync(CancellationToken cancellationToken);

    /// <summary>Keeps the address of the current request's Hasana as what push services are told, when it is an https one.</summary>
    Task KeepContactAsync(CancellationToken cancellationToken);

    /// <summary>The pair to sign messages with; null when there is none that can be read.</summary>
    Task<PushSigningKeys?> FindSigningKeysAsync(CancellationToken cancellationToken);
}
