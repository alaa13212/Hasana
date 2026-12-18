namespace Hasana.Infrastructure.Extensions;

internal static class StorageKeyExtensions
{
    private const int FOLDER_NAME_LENGTH = 2;
    private const string KEY_FORMAT = "N";

    /// <summary>What the keys of the Raw crawl's area of a storage start with.</summary>
    private const string RAW_CRAWL_AREA = "crawl/";

    /// <summary>A new key to keep a file under: 32 hexadecimal digits.</summary>
    public static string NewStorageKey() => Guid.NewGuid().ToString(KEY_FORMAT);

    /// <summary>A new key in the Raw crawl's area of the storage.</summary>
    public static string NewRawCrawlKey() => RAW_CRAWL_AREA + NewStorageKey();

    /// <summary>Where the file under <paramref name="key" /> lies in a storage: a folder named by its first two characters, then the key, inside the Raw crawl's area for a key of it; refuses a malformed key.</summary>
    public static string ToStoredPath(this string key)
    {
        string area = key.StartsWith(RAW_CRAWL_AREA, StringComparison.Ordinal) ? RAW_CRAWL_AREA : string.Empty;
        string name = key[area.Length..];
        return Guid.TryParseExact(name, KEY_FORMAT, out _)
            ? $"{area}{name[..FOLDER_NAME_LENGTH]}/{name}"
            : throw new ArgumentException("A storage key is 32 hexadecimal digits.", nameof(key));
    }
}
