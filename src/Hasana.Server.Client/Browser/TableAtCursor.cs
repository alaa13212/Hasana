namespace Hasana.Server.Client.Browser;

/// <summary>What the selection in a table of a text lets a person delete.</summary>
/// <param name="CanDeleteRow">Whether the selected rows may go: not the headings, nor all rows under them.</param>
/// <param name="CanDeleteColumn">Whether the selected columns may go: not all of the table's.</param>
public sealed record TableAtCursor(bool CanDeleteRow, bool CanDeleteColumn)
{
    /// <summary>Whether <paramref name="edit" /> can be made to the table.</summary>
    public bool Allows(TableEdit edit) => edit switch
    {
        TableEdit.DeleteRow => CanDeleteRow,
        TableEdit.DeleteColumn => CanDeleteColumn,
        _ => true,
    };
}
