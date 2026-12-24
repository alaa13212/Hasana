using Hasana.Domain.Push;

namespace Hasana.Application.Push;

/// <summary>A Push device as its person's list shows it.</summary>
/// <param name="IsHere">Whether it is the calling browser.</param>
/// <param name="IsExpired">Whether the push service no longer knows it, until Hasana is next opened there.</param>
public sealed record PushDeviceView(long Id, PushBrowser Browser, PushSystem System, DateTimeOffset LastUsedAt, bool IsHere, bool IsExpired)
{
    /// <summary>The view of <paramref name="device" /> in the browser with <paramref name="browserKey" />, null for one without a key.</summary>
    public static PushDeviceView From(PushDevice device, Guid? browserKey) => new(device.Id, device.Browser, device.System, device.LastUsedAt, device.BrowserKey == browserKey, device.Address is null);
}
