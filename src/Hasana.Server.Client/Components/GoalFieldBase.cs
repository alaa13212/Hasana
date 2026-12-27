using Hasana.Application.Goals;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>What a goal says of itself in one place, which whoever may change it changes there.</summary>
public abstract class GoalFieldBase : ComponentBase
{
    /// <summary>The element id of the value or of the button that changes it.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The id of the goal the field belongs to.</summary>
    [Parameter, EditorRequired]
    public long GoalId { get; set; }

    [Parameter, EditorRequired]
    public string GoalName { get; set; } = string.Empty;

    /// <summary>Whether the reader may change the field.</summary>
    [Parameter]
    public bool CanEdit { get; set; }

    /// <summary>Runs with the change the person makes.</summary>
    [Parameter]
    public EventCallback<GoalEditBase> OnEdit { get; set; }
}
