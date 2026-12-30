using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A dialog that asks the person to confirm, or the button that opens one.</summary>
public abstract class ConfirmComponentBase : ComponentBase
{
    /// <summary>The element id: of the dialog, or of the button, which the ids in its dialog start with.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The dialog's heading.</summary>
    [Parameter, EditorRequired]
    public string Title { get; set; } = string.Empty;

    /// <summary>What the dialog says about what is about to happen.</summary>
    [Parameter, EditorRequired]
    public RenderFragment Message { get; set; } = null!;

    /// <summary>The words on the button that leaves everything as it is; null for "Cancel".</summary>
    [Parameter]
    public string? DismissText { get; set; }

    /// <summary>What the dialog tells below its message; null for nothing.</summary>
    [Parameter]
    public RenderFragment? Details { get; set; }

    /// <summary>What the person may do instead, beside the confirming button, given the id of the dialog it closes; null for nothing.</summary>
    [Parameter]
    public RenderFragment<string>? Alternative { get; set; }

    /// <summary>Runs once the person confirms.</summary>
    [Parameter, EditorRequired]
    public EventCallback OnConfirm { get; set; }
}
