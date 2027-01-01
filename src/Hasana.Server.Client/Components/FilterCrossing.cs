namespace Hasana.Server.Client.Components;

/// <summary>How the focus goes from the fields of the filter menu to the values of the open one.</summary>
public enum FilterCrossing
{
    /// <summary>It stays where it is.</summary>
    None,

    /// <summary>A press opened the field: only a box to type in takes the focus, or on a phone the way back.</summary>
    Opened,

    /// <summary>The values take the focus.</summary>
    Entered,
}
