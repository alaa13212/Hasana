namespace Hasana.Domain.Comments;

/// <summary>What stood when a text was written that waited before it was sent.</summary>
public sealed class WrittenOver
{
    /// <summary>Which writing of the text its writer had read.</summary>
    public int Version { get; init; }

    /// <summary>The save of another editor that the writer went on from, which may have been taken since; null for none.</summary>
    public SaveTurn? After { get; init; }
}
