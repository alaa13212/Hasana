namespace Hasana.Server.Client.Selecting;

/// <summary>Rows whose tasks a person selects with the mouse, each named by its element id.</summary>
public interface ISelectableRows
{
    /// <summary>Adds the row's task to the Selection, or takes it out.</summary>
    Task ToggleAsync(string elementId);

    /// <summary>Selects the tasks from the row picked last to this one.</summary>
    Task ExtendToAsync(string elementId);

    /// <summary>Ends the Selection.</summary>
    Task EndAsync();
}
