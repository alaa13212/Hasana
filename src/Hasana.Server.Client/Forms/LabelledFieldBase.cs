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

    /// <summary>What shows on the page in place of <see cref="Label" />, such as those words with a hint; null for the words alone.</summary>
    [Parameter]
    public RenderFragment? LabelContent { get; set; }

    /// <summary>What names the answer on the page.</summary>
    protected RenderFragment ShownLabel => LabelContent ?? (builder => builder.AddContent(0, Label));
}
