namespace Hasana.Server.Client.Shortcuts;

/// <summary>The task open in the pane, which Shortcuts act on.</summary>
public interface IShortcutTask
{
    /// <summary>The id of the task.</summary>
    long TaskId { get; }

    /// <summary>The task as it stands for the person; null until it is read and while it is out of their sight.</summary>
    TaskStanding? Standing { get; }

    /// <summary>Runs <paramref name="action" /> as its click would, once those before it have ended, or says that the person may not.</summary>
    Task ActAsync(TaskAction action);

    /// <summary>Closes the pane of a task that is going away, without asking about what is written in it.</summary>
    Task CloseAsync();
}
