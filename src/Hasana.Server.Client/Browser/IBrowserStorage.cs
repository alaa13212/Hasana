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

    /// <summary>What is stored under every key that starts with <paramref name="prefix" />, by key.</summary>
    Task<IReadOnlyDictionary<string, string>> ListAsync(string prefix);

    /// <summary>Stores the next value in one step, unless something else than the expected one stands; whether it did.</summary>
    Task<bool> SwapAsync(StorageSwap swap);
}
