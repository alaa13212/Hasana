using Hasana.Application.LiveUpdates;

namespace Hasana.Server.Client.Offline;

/// <summary>What the signed-in person read lately, stored on this device to be read without a connection.</summary>
public interface IDeviceCopies
{
    /// <summary>How often everything was removed since the page opened.</summary>
    int ClearCount { get; }

    /// <summary>The answer stored for <paramref name="read" />; null for none, or when the browser does not answer.</summary>
    Task<StoredCopy?> FindAsync(StoredRead read);

    /// <summary>Whether the answer stored for <paramref name="read" /> is recent enough not to be read again.</summary>
    Task<bool> IsFreshAsync(StoredRead read);

    /// <summary>Stores <paramref name="json" /> as what Hasana now answers to <paramref name="read" />, unless everything is removed meanwhile; while nobody is signed in here only a public one, once somebody is.</summary>
    Task KeepAsync(StoredRead read, string json);

    /// <summary>Removes the answer stored for <paramref name="read" />.</summary>
    Task ForgetAsync(StoredRead read);

    /// <summary>Notes that Hasana answered this device, from which the time that copies stay counts.</summary>
    Task ConfirmAsync();

    /// <summary>Has the copies belong to <paramref name="personId" />, removing those of anybody else; null when nobody is signed in.</summary>
    Task BelongToAsync(long? personId);

    /// <summary>The projects and tasks with a copy, the one read last first.</summary>
    Task<IReadOnlyList<LiveItem>> ListItemsAsync();

    /// <summary>The reads about neither a project nor a task whose copy was made before <paramref name="time" />, the one read last first.</summary>
    Task<IReadOnlyList<StoredRead>> ListUncheckedAsync(DateTimeOffset time);

    /// <summary>Removes the copies about <paramref name="items" />.</summary>
    Task ForgetAboutAsync(IReadOnlyCollection<LiveItem> items);

    /// <summary>Removes everything and stores nothing more until somebody signs in.</summary>
    Task ClearAsync();
}
