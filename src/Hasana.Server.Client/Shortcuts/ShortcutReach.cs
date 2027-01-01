namespace Hasana.Server.Client.Shortcuts;

/// <summary>What a page must show for a Shortcut's key to do anything there.</summary>
public enum ShortcutReach
{
    /// <summary>Any page.</summary>
    Everywhere,

    /// <summary>A list whose rows the keys move through.</summary>
    Rows,

    /// <summary>Rows that stand in columns.</summary>
    Columns,

    /// <summary>A row the keys have highlighted.</summary>
    HighlightedRow,

    /// <summary>A list with rows that can be selected.</summary>
    SelectableRows,

    /// <summary>A Selection.</summary>
    Selection,

    /// <summary>A task open in the pane, a row the keys have highlighted, or a Selection.</summary>
    Task,

    /// <summary>A task open in the pane, or a Selection.</summary>
    OpenTask,

    /// <summary>A list of items of the Inbox.</summary>
    InboxItems,

    /// <summary>A page with the Filter menu.</summary>
    Filter,
}
