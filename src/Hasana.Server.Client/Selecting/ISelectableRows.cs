namespace Hasana.Server.Client.Selecting;

/// <summary>Rows a person selects with the mouse, each named by its element id.</summary>
public interface ISelectableRows
{
    /// <summary>Adds the row to the Selection, or takes it out.</summary>
    Task ToggleAsync(string elementId);

    /// <summary>Selects the rows from the one picked last to this one.</summary>
    Task ExtendToAsync(string elementId);

    /// <summary>Ends the Selection.</summary>
    Task EndAsync();

    /// <summary>Shows what can be done to the row at <paramref name="place" />, or to all that are selected when it is one of them.</summary>
    Task ShowMenuAsync(RowMenuPlace place);
}
