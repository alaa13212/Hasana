using Hasana.Application.Refusals;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A component that changes something on the server, shows what the server refuses it for and tells its page it changed.</summary>
public abstract class ActingComponentBase : ComponentBase
{
    /// <summary>What the last change was refused for; null when it was accepted.</summary>
    protected Refusal? Refusal { get; private set; }

    /// <summary>Runs after a change was made, so the page reads what changed again.</summary>
    [Parameter]
    public EventCallback OnChanged { get; set; }

    /// <summary>Runs <paramref name="change" />, keeps the reason it is refused for, if any, and tells the page.</summary>
    protected async Task ActAsync(Func<Task> change)
    {
        Refusal = null;
        try
        {
            await change();
        }
        catch (RefusedException refused)
        {
            Refusal = refused.Reason;
        }

        await OnChanged.InvokeAsync();
    }
}
