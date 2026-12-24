using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The answers of a person whose save met one that someone else made meanwhile.</summary>
public abstract class SavedMeanwhileBase : ComponentBase
{
    /// <summary>What saving over the other version also does, such as opening it to more people; null for nothing.</summary>
    [Parameter]
    public RenderFragment? Warning { get; set; }

    /// <summary>Runs when the person saves their answers over what someone else saved.</summary>
    [Parameter, EditorRequired]
    public EventCallback OnSaveMine { get; set; }

    /// <summary>Runs when the person drops their answers for what someone else saved.</summary>
    [Parameter, EditorRequired]
    public EventCallback OnSeeTheirs { get; set; }
}
