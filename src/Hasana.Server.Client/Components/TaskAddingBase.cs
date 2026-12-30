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

    /// <summary>Whether the offer to add a task for each pasted line shows.</summary>
    protected bool IsOfferingLines { get; private set; }

    /// <summary>The name typed in the box.</summary>
    protected abstract string TypedName { get; set; }

    /// <summary>Takes the offer away.</summary>
    protected Task CloseOfferAsync() => Offer?.CloseAsync() ?? Task.CompletedTask;

    /// <summary>Takes note of whether the offer <paramref name="isShown" />.</summary>
    protected void NoteOffer(bool isShown) => IsOfferingLines = isShown;

    /// <summary>Empties the box and runs <paramref name="add" /> while the person types on, giving the name back when it is refused and nothing was typed since.</summary>
    protected void AddAside(Func<Task<bool>> add)
    {
        string sent = TypedName;
        TypedName = string.Empty;
        _ = AddAsideAsync(sent, add);
    }

    /// <summary>Tells that something was added, which ends the offer.</summary>
    protected async Task AddedAsync()
    {
        await CloseOfferAsync();
        await OnAdded.InvokeAsync();
    }

    private async Task AddAsideAsync(string sent, Func<Task<bool>> add)
    {
        try
        {
            if (await add() || TypedName.Length > 0)
                return;

            TypedName = sent;
            StateHasChanged();
        }
        catch (Exception exception)
        {
            await DispatchExceptionAsync(exception);
        }
    }
}
