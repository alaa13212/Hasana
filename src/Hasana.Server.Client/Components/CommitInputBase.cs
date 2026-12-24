using Hasana.Domain.Localisation;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>An input whose answer is given when the person leaves it or presses Enter.</summary>
public abstract class CommitInputBase : ComponentBase
{
    /// <summary>The input's element id.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The words that name the answer.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>The words shown while the input is empty; null for the label.</summary>
    [Parameter]
    public string? Placeholder { get; set; }

    /// <summary>The direction the answer is typed in; null to follow the text.</summary>
    [Parameter]
    public TextDirection? Direction { get; set; }

    /// <summary>The HTML <c>inputmode</c>, which picks a phone's keyboard; null for the type's own.</summary>
    [Parameter]
    public string? InputMode { get; set; }

    [Parameter]
    public int? MaxLength { get; set; }

    /// <summary>Classes added to the input.</summary>
    [Parameter]
    public string? Class { get; set; }
}
