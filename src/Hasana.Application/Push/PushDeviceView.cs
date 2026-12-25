using Hasana.Domain.Push;

namespace Hasana.Application.Push;

/// <summary>A Push device as its person's list shows it.</summary>
/// <param name="IsHere">Whether it is the calling browser.</param>
/// <param name="IsQuiet">Whether it gets no messages until its person next opens Hasana there.</param>
public sealed record PushDeviceView(long Id, PushBrowser Browser, PushSystem System, DateTimeOffset LastUsedAt, bool IsHere, bool IsQuiet)
{
    /// <summary>The view of <paramref name="device" /> as <paramref name="readout" /> reads it.</summary>
    public static PushDeviceView From(PushDevice device, PushDeviceReadout readout) =>
        new(device.Id, device.Browser, device.System, device.LastUsedAt, device.BrowserKey == readout.BrowserKey, device.IsQuiet(readout.Now));
}
