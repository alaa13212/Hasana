using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Push;

/// <summary>The caller's Push devices; nobody sees or changes another person's.</summary>
[RemoteService]
public interface IPushDeviceService
{
    /// <summary>Whether push is on in the calling browser, what turning it on needs, and the caller's devices.</summary>
    Task<PushSetup> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Turns push on for the caller in the calling browser, in place of anyone it was on for there. Refuses with <see cref="Refusal.UnknownPushService" /> an address
    ///     that is not one of a known push service, and with <see cref="Refusal.InvalidPushKeys" /> keys no message can be encrypted for, and
    ///     with <see cref="Refusal.PushNotSetUp" /> on an install that cannot send push, and with <see cref="Refusal.PushTurnedOff" /> while a workspace admin has push off for everyone.
    /// </summary>
    Task TurnOnAsync(PushDeviceForm form, CancellationToken cancellationToken);

    /// <summary>Notes that the caller opened Hasana, or a message from it, on the calling browser and keeps its latest address and keys; false, ending push there for anyone else, when push is not on there for the caller.</summary>
    Task<bool> RenewAsync(PushDeviceForm form, CancellationToken cancellationToken);

    /// <summary>Ends push on one of the caller's devices; refuses any other with <see cref="Refusal.UnknownPushDevice" />.</summary>
    Task RemoveAsync(long deviceId, CancellationToken cancellationToken);
}
