using Hasana.Domain.Push;

namespace Hasana.Infrastructure.Push;

/// <summary>Hands encrypted messages to push services.</summary>
internal interface IPushSender
{
    /// <summary>Encrypts <paramref name="message" /> for <paramref name="device" />, which has an address, and hands it to its push service.</summary>
    Task<PushOutcome> SendAsync(PushDevice device, PushMessage message, CancellationToken cancellationToken);
}
