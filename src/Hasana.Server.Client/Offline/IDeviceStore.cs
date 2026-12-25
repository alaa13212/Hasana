namespace Hasana.Server.Client.Offline;

/// <summary>Everything of a person that this device stores.</summary>
public interface IDeviceStore
{
    /// <summary>Stores My Tasks, the Inbox and the Private notes as they stand, and removes the copies of what the person may no longer read; a call while that runs waits for it.</summary>
    Task RefreshAsync();

    /// <summary>Removes every copy and every text not sent yet.</summary>
    Task ClearAsync();
}
