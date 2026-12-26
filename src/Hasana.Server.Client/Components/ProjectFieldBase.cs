using Hasana.Application.Projects;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>What a project says of itself in one place, which whoever works on it changes there.</summary>
public abstract class ProjectFieldBase : ComponentBase
{
    /// <summary>The id of the project the field belongs to.</summary>
    [Parameter, EditorRequired]
    public long ProjectId { get; set; }

    /// <summary>Whether the reader may change the field.</summary>
    [Parameter]
    public bool CanEdit { get; set; }

    /// <summary>Runs with the change the person makes.</summary>
    [Parameter]
    public EventCallback<ProjectEditBase> OnEdit { get; set; }
}
