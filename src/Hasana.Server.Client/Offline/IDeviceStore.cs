namespace Hasana.Server.Client.Offline;

/// <summary>Everything of a person that this device stores.</summary>
public interface IDeviceStore
{
    /// <summary>Removes the copies of the projects and tasks the person may no longer read; whether a list stored here still names one of them, or that could not be found out.</summary>
    Task<bool> CheckAsync();

    /// <summary>
    ///     Stores My Tasks, the Inbox and the Private notes, reading again what is not stored, was stored a while ago or may name what the person may no longer read, and removes the copies of
    ///     projects and tasks they may no longer read; a call while that runs waits for it. A hidden page leaves out the tasks of My Tasks.
    /// </summary>
    Task RefreshAsync();

    /// <summary>Refreshes again when the last refresh left tasks out.</summary>
    Task FinishAsync();

    /// <summary>Removes every copy and every text not sent yet.</summary>
    Task ClearAsync();
}
