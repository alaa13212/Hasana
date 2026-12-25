namespace Hasana.Server.Client.Shortcuts;

/// <summary>The task open in the pane, which Shortcuts act on.</summary>
public interface IShortcutTask
{
    /// <summary>The id of the task.</summary>
    long TaskId { get; }

    /// <summary>Runs the action of <paramref name="shortcut" /> as its click would, once those before it have ended, or says that the person may not.</summary>
    Task ActAsync(Shortcut shortcut);
}
