namespace Hasana.Server.Client.Components;

/// <summary>Where a picker lists the option at <paramref name="Index" /> of its items: under which words, and with which note after its own.</summary>
public readonly record struct PickerPlace(int Index, string? Group, string? Note = null)
{
    /// <summary>Whether the option stands among the recent ones.</summary>
    public bool IsRecent { get; init; }
}
