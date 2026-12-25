using Hasana.Application.Tasks;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A box that adds a task by its name, or one for each line pasted into it with <typeparamref name="TForm" />.</summary>
public abstract class TaskAddingBase<TForm> : ComponentBase where TForm : TaskNamesFormBase, new()
{
    /// <summary>Runs once a task, or one for each pasted line, was added.</summary>
    [Parameter]
    public EventCallback OnAdded { get; set; }

    /// <summary>The offer to add a task for each pasted line.</summary>
    protected PastedTasksOffer<TForm>? Offer { get; set; }

    /// <summary>Takes the offer away.</summary>
    protected void CloseOffer() => Offer?.Close();

    /// <summary>Tells that something was added, which ends the offer.</summary>
    protected Task AddedAsync()
    {
        CloseOffer();
        return OnAdded.InvokeAsync();
    }
}
