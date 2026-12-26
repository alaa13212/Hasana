namespace Hasana.Server.Client.Offline;

/// <summary>The browser's database of copies: answers by key that outlive a reload, of which the oldest go once there are too many.</summary>
public interface IBrowserCopies
{
    /// <summary>The key of the mark that names whom the copies belong to.</summary>
    const string OWNER = "owner";

    /// <summary>The text marked under <paramref name="key" />; null when there is none or the browser blocks storage.</summary>
    Task<string?> GetAsync(string key);

    /// <summary>The copy stored under <paramref name="key" />; null when there is none or the browser blocks storage.</summary>
    Task<KeptCopy?> GetCopyAsync(string key);

    /// <summary>The label of the copy under each of <paramref name="keys" />, in their order; null for one that is not stored, and none at all when the browser blocks storage.</summary>
    Task<IReadOnlyList<string?>> GetLabelsAsync(IReadOnlyList<string> keys);

    /// <summary>Stores <paramref name="copy" />, unless the copies belong to someone else or nobody by then.</summary>
    Task SetAsync(OwnedCopy copy);

    /// <summary>Stores <paramref name="text" />, which tells of the copies, under <paramref name="key" />; it is no copy itself and never goes for others.</summary>
    Task MarkAsync(string key, string text);

    /// <summary>The key of every copy, newest first.</summary>
    Task<IReadOnlyList<string>> ListAsync();

    /// <summary>Removes what is stored under <paramref name="keys" />.</summary>
    Task RemoveAsync(IReadOnlyList<string> keys);

    /// <summary>Removes everything.</summary>
    Task ClearAsync();
}
