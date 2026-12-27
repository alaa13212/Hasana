using Hasana.Domain.Push;

namespace Hasana.Application.Push;

/// <summary>How push stands for the caller, who sees only the <c>Devices</c> of their own, the last used first.</summary>
/// <param name="PublicKey">Hasana's public key a browser turns push on with; null while the install has no https address or no secret key and cannot send push.</param>
/// <param name="IsOnHere">Whether push is on for the caller in the calling browser, quiet or not.</param>
public sealed record PushSetup(string? PublicKey, bool IsOnHere, IReadOnlyList<PushDeviceView> Devices)
{
    /// <summary>Whether a workspace admin turned push off for everyone, which keeps the devices.</summary>
    public bool IsOffForEveryone { get; init; }

    /// <summary>How push stands for the person whose <paramref name="devices" /> these are, in their order.</summary>
    public static PushSetup From(IReadOnlyList<PushDevice> devices, PushSetupReadout readout) =>
        new(readout.PublicKey, devices.Any(device => device.BrowserKey == readout.Here.BrowserKey), devices.Select(device => PushDeviceView.From(device, readout.Here)).ToList())
        {
            IsOffForEveryone = readout.IsOffForEveryone,
        };

    /// <summary>The setup without <paramref name="device" />.</summary>
    public PushSetup Without(PushDeviceView device) => this with { IsOnHere = IsOnHere && !device.IsHere, Devices = Devices.Where(other => other.Id != device.Id).ToList() };
}

/// <summary>Hasana's public key, null while it cannot send push, the calling browser and the moment, and whether push is off for everyone.</summary>
public readonly record struct PushSetupReadout(string? PublicKey, PushDeviceReadout Here, bool IsOffForEveryone);
