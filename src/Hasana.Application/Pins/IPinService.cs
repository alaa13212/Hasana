using Hasana.Application.Refusals;
using Hasana.Domain.Pins;
using Hasana.RemoteService;

namespace Hasana.Application.Pins;

[RemoteService]
public interface IPinService
{
    /// <summary>The caller's Pins in the order they dragged them, without those on something the caller may not read now.</summary>
    Task<IReadOnlyList<PinListing>> GetPinsAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Pins something to the caller's menu, at its end or before another Pin; pinning it again changes nothing. Refuses with <see cref="Refusal.UnknownProject" />,
    ///     <see cref="Refusal.UnknownPortfolio" />, <see cref="Refusal.UnknownTeam" /> or <see cref="Refusal.UnknownNamedView" />, also for a view that is the caller's own and has no link.
    /// </summary>
    Task PinAsync(NewPinForm form, CancellationToken cancellationToken);

    /// <summary>Takes something off the caller's menu; what is not pinned changes nothing.</summary>
    Task UnpinAsync(PinSubject subject, CancellationToken cancellationToken);

    /// <summary>Moves one of the caller's Pins to the place of another; changes nothing when either is gone.</summary>
    Task MovePinAsync(MovePinForm form, CancellationToken cancellationToken);
}
