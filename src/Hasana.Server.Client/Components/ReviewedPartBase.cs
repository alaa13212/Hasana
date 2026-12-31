using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A part of the screen about one Deliverable of the review of a task.</summary>
public abstract class ReviewedPartBase : ComponentBase
{
    [Parameter, EditorRequired]
    public ReviewedPart Part { get; set; } = null!;
}
