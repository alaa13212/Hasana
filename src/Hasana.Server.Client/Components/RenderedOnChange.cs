using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace Hasana.Server.Client.Components;

/// <summary>A part of a screen that its parent renders again only with other <see cref="Inputs" /> than it shows.</summary>
public sealed class RenderedOnChange<TInputs> : IComponent where TInputs : class, IEquatable<TInputs>
{
    private RenderHandle _handle;
    private TInputs? _shown;

    /// <summary>Every value that the content reads and that can change while it shows.</summary>
    [Parameter, EditorRequired]
    public TInputs Inputs { get; set; } = null!;

    /// <summary>What is shown of the inputs.</summary>
    [Parameter, EditorRequired]
    public RenderFragment<TInputs> ChildContent { get; set; } = null!;

    public void Attach(RenderHandle renderHandle) => _handle = renderHandle;

    public Task SetParametersAsync(ParameterView parameters)
    {
        parameters.SetParameterProperties(this);
        if (!Inputs.Equals(_shown))
            _handle.Render(Build);

        return Task.CompletedTask;
    }

    private void Build(RenderTreeBuilder builder)
    {
        _shown = Inputs;
        ChildContent(Inputs)(builder);
    }
}
