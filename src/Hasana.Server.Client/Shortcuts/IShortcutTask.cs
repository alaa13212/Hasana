namespace Hasana.Server.Client.Shortcuts;

/// <summary>The task open in the pane, which Shortcuts act on.</summary>
public interface IShortcutTask
{
    /// <summary>Runs the action of <paramref name="shortcut" /> as its click would, or says that the person may not.</summary>
    Task ActAsync(Shortcut shortcut);
}
