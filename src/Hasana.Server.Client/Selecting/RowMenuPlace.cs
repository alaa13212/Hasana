namespace Hasana.Server.Client.Selecting;

/// <summary>The row whose menu the person asks for, by its element id, and where the pointer is in the window, in pixels from the left and the top.</summary>
public readonly record struct RowMenuPlace(string ElementId, double Left, double Top);
