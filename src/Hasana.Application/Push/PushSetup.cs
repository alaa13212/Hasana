namespace Hasana.Application.Push;

/// <summary>How push stands for the caller, who sees only the <c>Devices</c> of their own that the push service still knows, the last used first.</summary>
/// <param name="PublicKey">Hasana's public key a browser turns push on with; null while the install cannot send push.</param>
/// <param name="IsOnHere">Whether push is on for the caller in the calling browser, expired or not.</param>
public sealed record PushSetup(string? PublicKey, bool IsOnHere, IReadOnlyList<PushDeviceView> Devices);
