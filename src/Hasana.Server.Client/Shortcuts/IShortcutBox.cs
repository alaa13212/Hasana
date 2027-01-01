namespace Hasana.Server.Client.Shortcuts;

/// <summary>The search box that Shortcuts open.</summary>
public interface IShortcutBox
{
    /// <summary>Puts the cursor in the box with nothing typed and opens the list under it, above every open dialog; a list already open stays as it is.</summary>
    Task OpenAsync();

    /// <summary>Puts the cursor in the box: in the words of the search page, and with the list open on every other page.</summary>
    Task GoToAsync();
}
