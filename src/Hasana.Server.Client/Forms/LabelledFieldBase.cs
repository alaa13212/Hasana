using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Forms;

/// <summary>A field that asks for one answer under the words that name it.</summary>
public abstract class LabelledFieldBase : ComponentBase
{
    /// <summary>The element id of what takes the answer, which the ids of its hint, refusal and other parts start with.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The words that name the answer.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>What follows <see cref="Label" /> on the page, such as words a person typed; null for nothing.</summary>
    [Parameter]
    public RenderFragment? LabelContent { get; set; }
}
