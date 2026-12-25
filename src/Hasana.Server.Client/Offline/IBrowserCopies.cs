namespace Hasana.Server.Client.Offline;

/// <summary>The browser's database of copies: texts by key that outlive a reload, of which the oldest go once there are too many.</summary>
public interface IBrowserCopies
{
    /// <summary>The text stored under <paramref name="key" />; null when there is none or the browser blocks storage.</summary>
    Task<string?> GetAsync(string key);

    /// <summary>Stores <paramref name="text" /> under <paramref name="key" />.</summary>
    Task SetAsync(string key, string text);

    /// <summary>The key of everything stored, newest first.</summary>
    Task<IReadOnlyList<string>> ListAsync();

    /// <summary>Removes what is stored under <paramref name="keys" />.</summary>
    Task RemoveAsync(IReadOnlyList<string> keys);

    /// <summary>Removes everything.</summary>
    Task ClearAsync();
}
