namespace Hasana.Domain.Comments;

/// <summary>What stood when a text was written that waited before it was sent.</summary>
public sealed class WrittenOver
{
    /// <summary>Which writing of the text its writer had read.</summary>
    public int Version { get; init; }

    /// <summary>The number of the last save of its editor that was confirmed; 0 for none.</summary>
    public int Number { get; init; }

    /// <summary>Whether <paramref name="item" /> still says what it said then, or what the editor of <paramref name="turn" /> itself saved after that.</summary>
    public bool IsStanding(IDescribed item, SaveTurn turn) =>
        item.DescriptionVersion == Version || (item.DescriptionVersion == Version + 1 && IsOwnSave(item.DescriptionTurn, turn));

    private bool IsOwnSave(SaveTurn standing, SaveTurn turn) => turn.IsNumbered && standing.EditorId == turn.EditorId && standing.Number > Number;
}
