namespace Hasana.Server.Client.Offline;

/// <summary>Whether Hasana can be reached from this device, as the last call to it showed.</summary>
public interface IConnection
{
    /// <summary>Raised when the connection is lost and when it is back.</summary>
    event EventHandler? Changed;

    /// <summary>Raised whenever Hasana answers.</summary>
    event EventHandler? Answered;

    /// <summary>Whether the last call had no answer.</summary>
    bool IsOffline { get; }

    /// <summary>When Hasana last answered this page; null before its first answer.</summary>
    DateTimeOffset? AnsweredAt { get; }

    /// <summary>Notes that Hasana answered.</summary>
    void Answer();

    /// <summary>Notes that a call had no answer.</summary>
    void Lose();
}
