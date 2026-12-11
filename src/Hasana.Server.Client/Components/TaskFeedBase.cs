using Hasana.Application.Refusals;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A list a task shows, read when the task changes and again on request; a task the person may not read shows an empty list.</summary>
public abstract class TaskFeedBase<TEntry> : ActingComponentBase
{
    private long _loaded;

    /// <summary>The id of the task whose entries show.</summary>
    [Parameter, EditorRequired]
    public long TaskId { get; set; }

    /// <summary>The entries read last; null until the first read ends.</summary>
    protected IReadOnlyList<TEntry>? Entries { get; private set; }

    protected override async Task OnParametersSetAsync()
    {
        if (_loaded == TaskId)
            return;

        _loaded = TaskId;
        await LoadAsync();
    }

    /// <summary>The task's entries as the server holds them now.</summary>
    protected abstract Task<IReadOnlyList<TEntry>> ReadAsync();

    /// <summary>Reads the entries again.</summary>
    protected async Task LoadAsync()
    {
        try
        {
            Entries = await ReadAsync();
        }
        catch (RefusedException)
        {
            Entries = [];
        }
    }
}
