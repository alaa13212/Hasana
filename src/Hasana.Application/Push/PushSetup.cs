namespace Hasana.Application.Push;

/// <summary>How push stands for the caller, who sees only the <c>Devices</c> of their own, the last used first.</summary>
/// <param name="PublicKey">Hasana's public key a browser turns push on with; null while the install has no https address or no secret key and cannot send push.</param>
/// <param name="IsOnHere">Whether push is on for the caller in the calling browser, expired or not.</param>
public sealed record PushSetup(string? PublicKey, bool IsOnHere, IReadOnlyList<PushDeviceView> Devices)
{
    /// <summary>Whether a workspace admin turned push off for everyone, which keeps the devices.</summary>
    public bool IsOffForEveryone { get; init; }
}
