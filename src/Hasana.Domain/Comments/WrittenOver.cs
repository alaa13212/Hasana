namespace Hasana.Domain.Comments;

/// <summary>What stood when a text was written that waited before it was sent.</summary>
public sealed class WrittenOver
{
    /// <summary>Which writing of the text its writer had read.</summary>
    public int Version { get; init; }

    /// <summary>The last save of each earlier editor that the writer went on from, any of which may have been taken with its answer lost.</summary>
    public IReadOnlyList<SaveTurn> After { get; init; } = [];
}
