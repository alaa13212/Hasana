namespace Hasana.Server.Client.Components;

/// <summary>An arrow key pressed on the handle of an item in a list.</summary>
/// <param name="Place">Where the item stands among the <paramref name="Count" /> of the list, counting from 0.</param>
/// <param name="Places">How far down it moves, less than none for up.</param>
public readonly record struct ListNudge(int Place, int Places, int Count)
{
    /// <summary>Where the item comes to stand.</summary>
    public int Target => Place + Places;

    /// <summary>The element id of the handle that has focus once the item moved.</summary>
    public required string HandleId { get; init; }

    /// <summary>Whether the item stays in the list.</summary>
    public bool IsWithinList => Target >= 0 && Target < Count;
}
