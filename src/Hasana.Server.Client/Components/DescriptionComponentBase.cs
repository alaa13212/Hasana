using Hasana.Server.Client.Descriptions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The description of one item on its own page; the same item for the component's life.</summary>
public abstract class DescriptionComponentBase : ComponentBase
{
    /// <summary>Runs after the person changed the description.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Classes added to the section.</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Where the item's description is kept.</summary>
    protected DescriptionStore Store { get; private set; } = null!;

    protected override void OnInitialized() => Store = CreateStore();

    protected abstract DescriptionStore CreateStore();
}
