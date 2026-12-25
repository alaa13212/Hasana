namespace Hasana.Server.Client.Browser;

/// <summary>The browser's local storage: string values that outlive a reload on this device.</summary>
public interface IBrowserStorage
{
    /// <summary>The value stored under <paramref name="key" />, or null when there is none or storage is blocked.</summary>
    Task<string?> GetAsync(string key);

    /// <summary>Stores <paramref name="value" /> under <paramref name="key" />; false when the browser blocks storage.</summary>
    Task<bool> SetAsync(string key, string value);

    /// <summary>Removes what is stored under <paramref name="key" />, if anything.</summary>
    Task RemoveAsync(string key);
}
