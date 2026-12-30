using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Forms;

/// <summary>What a field that picks several items takes: its name, the ids picked, and which of them stay.</summary>
public abstract class PickedFieldBase : ComponentBase
{
    /// <summary>The picker's element id.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The words that name the answer.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>The ids of the items picked.</summary>
    [Parameter]
    public IReadOnlyList<long> Value { get; set; } = [];

    [Parameter]
    public EventCallback<IReadOnlyList<long>> ValueChanged { get; set; }

    /// <summary>Whether a dialog that holds the field opens with it in focus.</summary>
    [Parameter]
    public bool IsFocused { get; set; }

    /// <summary>The ids of the picked items that cannot be taken off.</summary>
    [Parameter]
    public IReadOnlyList<long> Locked { get; set; } = [];

    /// <summary>The words beside a picked item that cannot be taken off.</summary>
    [Parameter]
    public string LockedText { get; set; } = string.Empty;

    /// <summary>The ids of the items that carry a mark.</summary>
    [Parameter]
    public IReadOnlyList<long> Marked { get; set; } = [];

    /// <summary>The words of the mark.</summary>
    [Parameter]
    public string MarkedText { get; set; } = string.Empty;
}
