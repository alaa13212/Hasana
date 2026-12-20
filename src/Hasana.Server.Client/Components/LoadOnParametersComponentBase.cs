namespace Hasana.Server.Client.Components;

/// <summary>An <see cref="ActingComponentBase" /> that reads its data afresh each time its parameters are set.</summary>
public abstract class LoadOnParametersComponentBase : ActingComponentBase
{
    protected sealed override async Task OnParametersSetAsync()
    {
        await base.OnParametersSetAsync();
        await LoadAsync();
    }
}
