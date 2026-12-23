using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>What every list of an item's own changes takes, to show them in an <see cref="ActivitySection{TEntry}" />.</summary>
public abstract class ActivityListBase<TEntry> : ComponentBase
{
    /// <summary>The latest entries, newest first.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<TEntry> Latest { get; set; } = [];

    /// <summary>Whether the activity holds more than <see cref="Latest" />.</summary>
    [Parameter]
    public bool HasMore { get; set; }

    /// <summary>Classes added to the section.</summary>
    [Parameter]
    public string? Class { get; set; }
}
