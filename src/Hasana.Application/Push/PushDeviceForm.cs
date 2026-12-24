using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Push;

namespace Hasana.Application.Push;

/// <summary>What a browser hands Hasana to be reached by push.</summary>
public sealed class PushDeviceForm
{
    /// <summary>The address at the browser's push service.</summary>
    [RequiredText(Refusal.UnknownPushService, PushDevice.MAX_ADDRESS_LENGTH)]
    public string Address { get; set; } = string.Empty;

    /// <summary>The browser's public key, as Base64URL text.</summary>
    [RequiredText(Refusal.InvalidPushKeys, PushDevice.MAX_KEY_LENGTH)]
    public string PublicKey { get; set; } = string.Empty;

    /// <summary>The secret the browser shares, as Base64URL text.</summary>
    [RequiredText(Refusal.InvalidPushKeys, PushDevice.MAX_KEY_LENGTH)]
    public string Secret { get; set; } = string.Empty;

    /// <summary>Whether the device has a touch screen, which tells an iPad from a Mac.</summary>
    public bool HasTouch { get; set; }
}
