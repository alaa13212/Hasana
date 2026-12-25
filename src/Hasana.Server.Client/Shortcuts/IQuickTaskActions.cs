namespace Hasana.Server.Client.Shortcuts;

/// <summary>The actions on a task that ask the person for no answer.</summary>
public interface IQuickTaskActions
{
    /// <summary>Runs <paramref name="action" /> on the task as <paramref name="standing" /> shows it, offering Undo where a click does.</summary>
    Task RunAsync(TaskAction action, TaskStanding standing);
}
