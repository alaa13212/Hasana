namespace Hasana.Server.Client.Shortcuts;

/// <summary>The actions on a task that ask the person for no answer.</summary>
public interface IQuickTaskActions
{
    /// <summary>Runs the action of <paramref name="shortcut" /> on the task as <paramref name="standing" /> shows it, offering Undo where a click does.</summary>
    Task RunAsync(Shortcut shortcut, TaskStanding standing);
}
