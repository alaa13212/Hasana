using Hasana.Application.Pins;
using Hasana.Application.Refusals;
using Hasana.Domain.Pins;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Offline;

namespace Hasana.Server.Client.Navigation;

internal sealed class Pins : IPins
{
    public event EventHandler? Changed;

    private readonly IPinService _service;
    private readonly LateReading _reading = new();
    private readonly ShownWithChanges<IReadOnlyList<PinListing>> _changes;

    public IReadOnlyList<PinListing> Items => _changes.Shown?.Where(pin => !pin.IsPutAway).ToList() ?? [];

    public Pins(IPinService service)
    {
        _service = service;
        _changes = new ShownWithChanges<IReadOnlyList<PinListing>>(RaiseChanged);
    }

    public bool? IsPinned(PinSubject subject) => _changes.Shown?.Any(pin => pin.Subject == subject);

    public async Task LoadAsync()
    {
        try
        {
            await _changes.ReadAsync(ReadAsync);
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.NoConnection)
        {
            return;
        }

        RaiseChanged();
    }

    public Task PinAsync(PinListing added, PinSubject? before = null) => MakeAsync(
        pins => pins.Any(pin => pin.Subject == added.Subject) ? pins : [.. pins.TakeWhile(pin => pin.Subject != before), added, .. pins.SkipWhile(pin => pin.Subject != before)],
        () => _service.PinAsync(new NewPinForm { Subject = added.Subject, Before = before }, CancellationToken.None));

    public Task UnpinAsync(PinSubject subject) => MakeAsync(pins => pins.Without(pin => pin.Subject == subject), () => _service.UnpinAsync(subject, CancellationToken.None));

    public Task MoveAsync(PinSubject subject, PinSubject placeOf) => MakeAsync(
        pins => pins.Moving(pin => pin.Subject == subject, IndexOf(pins, placeOf) - IndexOf(pins, subject)),
        () => _service.MovePinAsync(new MovePinForm { Subject = subject, PlaceOf = placeOf }, CancellationToken.None));

    private static int IndexOf(IReadOnlyList<PinListing> pins, PinSubject subject) => pins.TakeWhile(pin => pin.Subject != subject).Count();

    /// <summary>The Pins as Hasana answers them, or as a stored copy holds them while the answer takes long, which then replaces the copy.</summary>
    private async Task<IReadOnlyList<PinListing>> ReadAsync()
    {
        IReadOnlyList<PinListing> read = [];
        await _reading.ReadAsync(() => _service.GetPinsAsync(CancellationToken.None), (answer, isLate) =>
        {
            if (isLate)
                ShowLate(answer);
            else
                read = answer;

            return Task.CompletedTask;
        });
        return read;
    }

    private void ShowLate(IReadOnlyList<PinListing> answer)
    {
        _changes.Take(answer);
        RaiseChanged();
    }

    private async Task MakeAsync(Func<IReadOnlyList<PinListing>, IReadOnlyList<PinListing>> make, Func<Task> send)
    {
        await _changes.MakeAsync(make, send);
        await LoadAsync();
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
