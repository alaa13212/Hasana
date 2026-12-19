namespace Hasana.Application.Positions;

/// <summary>What moving something in an ordered list asks, besides which thing: how many places down the list it moves, or up when negative.</summary>
public abstract class MoveByPlacesFormBase
{
    public int Places { get; set; }
}
