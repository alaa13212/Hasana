using Hasana.Application.Branding;
using Hasana.Server.Client.Branding;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>The base for what shows the organisation's branding and follows its changes.</summary>
public abstract class BrandedComponentBase : ComponentBase, IDisposable
{
    [Inject]
    private IBrandingState State { get; set; } = null!;

    protected OrganisationBranding Branding => State.Current;

    public void Dispose() => State.Changed -= Refresh;

    protected override Task OnInitializedAsync()
    {
        State.Changed += Refresh;
        return State.LoadAsync();
    }

    private void Refresh(object? sender, EventArgs args) => _ = InvokeAsync(StateHasChanged);
}
