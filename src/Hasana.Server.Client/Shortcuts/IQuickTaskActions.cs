namespace Hasana.Server.Client.Shortcuts;

/// <summary>The actions on a task that ask the person for no answer.</summary>
public interface IQuickTaskActions
{
    /// <summary>Runs the action <paramref name="asked" /> for, offering Undo where a click does.</summary>
    Task RunAsync(AskedAction asked);
}
