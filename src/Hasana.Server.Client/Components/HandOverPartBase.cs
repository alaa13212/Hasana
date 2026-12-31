using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A part of the screen with which a person hands over a missing Expected deliverable.</summary>
public abstract class HandOverPartBase : ComponentBase
{
    /// <summary>What the element ids of its fields and buttons start with.</summary>
    [Parameter, EditorRequired]
    public string Id { get; set; } = string.Empty;

    /// <summary>The missing Expected deliverable.</summary>
    [Parameter, EditorRequired]
    public ExpectedDeliverableView Item { get; set; } = null!;

    /// <summary>Its task, whose attachments and Deliverables it may be handed over as.</summary>
    [Parameter, EditorRequired]
    public TaskDetail Detail { get; set; } = null!;

    /// <summary>Runs with what the person picks to hand it over as.</summary>
    [Parameter]
    public EventCallback<PickedHandOver> OnHandOver { get; set; }

    protected ExpectedDeliverableKey Key => new(Detail.Id, Item.Id);
}
