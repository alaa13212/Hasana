using Hasana.Application.Filtering;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A searched list whose options are what a condition of a filter asks for.</summary>
public abstract class FilterListBase : ComponentBase
{
    /// <summary>What the element ids of the list start with.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The words that name what is picked.</summary>
    [Parameter, EditorRequired]
    public string Label { get; set; } = string.Empty;

    /// <summary>The condition whose values are picked.</summary>
    [Parameter, EditorRequired]
    public FilterCondition Condition { get; set; } = null!;

    /// <summary>Runs once the condition was changed.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Runs when the person goes back to the fields.</summary>
    [Parameter]
    public EventCallback OnBack { get; set; }
}
