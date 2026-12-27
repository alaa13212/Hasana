using Hasana.Server.Client.Selecting;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>Works on the rows a page lists, which a Selection may take several of.</summary>
public abstract class SelectableRowsBase : ComponentBase
{
    /// <summary>The rows listed, in the order they stand on the page, drawn yet or not.</summary>
    [Parameter, EditorRequired]
    public IReadOnlyList<ShortcutTarget> Rows { get; set; } = [];

    /// <summary>The page as a Selection on it moves between its sections; null where it has none.</summary>
    [Parameter]
    public SelectionPlace? Place { get; set; }

    /// <summary>Shows what a change of the Selection makes of the page at once and sends the change; null for a page that changes once it is read again.</summary>
    [Parameter]
    public Func<SelectionChange, Func<Task>, Task>? MakeAtOnce { get; set; }

    /// <summary>What puts selected items of the Inbox away; null on a page of tasks.</summary>
    [Parameter]
    public ItemPutAway? PutAway { get; set; }
}
