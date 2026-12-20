using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A control where the person picks one of a list of items.</summary>
public abstract class PickerBase<TValue> : ComponentBase
{
    /// <summary>The words that name what is picked.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>The items, in the order they are shown.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<TValue> Items { get; set; } = [];

    /// <summary>The words shown for an item.</summary>
    [Parameter, EditorRequired]
    public Func<TValue, string> ItemText { get; set; } = item => item?.ToString() ?? string.Empty;

    /// <summary>Runs with the item the person picks.</summary>
    [Parameter]
    public EventCallback<TValue> ValueChanged { get; set; }
}
