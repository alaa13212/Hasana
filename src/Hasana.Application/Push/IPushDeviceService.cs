using Hasana.Application.Refusals;
using Hasana.Domain.Push;
using Hasana.RemoteService;

namespace Hasana.Application.Push;

/// <summary>The caller's Push devices; nobody sees or changes another person's.</summary>
[RemoteService]
public interface IPushDeviceService
{
    /// <summary>Whether push is on in the calling browser, what turning it on needs, and the caller's devices.</summary>
    Task<PushSetup> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Turns push on for the caller in the calling browser, in place of anyone it was on for there and, past <see cref="PushDevice.MAX_PER_PERSON" /> devices, of the caller's device used longest ago. Refuses with <see cref="Refusal.UnknownPushService" />, <see cref="Refusal.InvalidPushKeys" />,
    ///     <see cref="Refusal.PushNotSetUp" /> on an install that cannot send push, <see cref="Refusal.PushTurnedOff" /> while a workspace admin has push off for everyone,
    ///     and <see cref="Refusal.SessionEndedBySecurityChange" /> in a session from before the caller's password was last reset or their authenticator code last added or removed.
    /// </summary>
    Task TurnOnAsync(PushDeviceForm form, CancellationToken cancellationToken);

    /// <summary>Notes that the caller opened Hasana, or a message from it, on the calling browser and keeps its latest address and keys; false, ending push there for anyone else, when push is not on there for the caller. Refuses with <see cref="Refusal.SessionEndedBySecurityChange" /> as <see cref="TurnOnAsync" /> does.</summary>
    Task<bool> RenewAsync(PushDeviceForm form, CancellationToken cancellationToken);

    /// <summary>Ends push on one of the caller's devices; refuses any other with <see cref="Refusal.UnknownPushDevice" />.</summary>
    Task RemoveAsync(long deviceId, CancellationToken cancellationToken);
}
