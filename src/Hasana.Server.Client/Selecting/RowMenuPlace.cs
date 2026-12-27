namespace Hasana.Server.Client.Selecting;

/// <summary>The row whose menu the person asks for, by its element id, and where the pointer is in the window, in pixels from the left and the top.</summary>
public readonly record struct RowMenuPlace(string ElementId, double Left, double Top)
{
    /// <summary>The id of the task the row opens; null where rows are known by their element ids.</summary>
    public long? TaskId { get; init; }
}
