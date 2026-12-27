using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A picker of one control, which can hold the focus and be turned off.</summary>
public abstract class FocusablePickerBase<TValue> : PickerBase<TValue>
{
    /// <summary>Whether nothing can be picked now.</summary>
    [Parameter]
    public bool IsDisabled { get; set; }

    /// <summary>Whether a dialog that holds the picker opens with it in focus.</summary>
    [Parameter]
    public bool IsFocused { get; set; }
}
