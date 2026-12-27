namespace Hasana.Server.Client.Navigation;

/// <summary>How many new things the person's Inbox holds, for every link to it on the page.</summary>
public interface IInboxCount
{
    /// <summary>Raised after <see cref="NewCount" /> changed.</summary>
    event EventHandler? Changed;

    /// <summary>The count read last; 0 until it is read.</summary>
    int NewCount { get; }

    /// <summary>Has every link show <paramref name="count" />.</summary>
    void Show(int count);
}
