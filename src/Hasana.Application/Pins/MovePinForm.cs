using Hasana.Domain.Pins;

namespace Hasana.Application.Pins;

/// <summary>What reordering the menu asks: the Pin to move and the one whose place it takes.</summary>
public sealed class MovePinForm
{
    public PinSubject Subject { get; set; }

    public PinSubject PlaceOf { get; set; }
}
