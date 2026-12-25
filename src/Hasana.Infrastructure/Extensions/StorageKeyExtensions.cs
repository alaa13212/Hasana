namespace Hasana.Infrastructure.Extensions;

internal static class StorageKeyExtensions
{
    private const int FOLDER_NAME_LENGTH = 2;
    private const string KEY_FORMAT = "N";

    /// <summary>What the keys of the Raw crawl's area of a storage start with.</summary>
    private const string RAW_CRAWL_AREA = "crawl/";

    /// <summary>What the key of a small copy ends with, after the key of its picture.</summary>
    private const string SMALL_COPY_ENDING = ".small";

    /// <summary>A new key to keep a file under: 32 hexadecimal digits.</summary>
    public static string NewStorageKey() => Guid.NewGuid().ToString(KEY_FORMAT);

    /// <summary>A new key in the Raw crawl's area of the storage.</summary>
    public static string NewRawCrawlKey() => RAW_CRAWL_AREA + NewStorageKey();

    /// <summary>The key the small copy of the picture under <paramref name="key" /> is kept under.</summary>
    public static string ToSmallCopyKey(this string key) => key + SMALL_COPY_ENDING;

    /// <summary>Where the file under <paramref name="key" /> lies in a storage: a folder named by its first two characters, then the key, inside the Raw crawl's area for a key of it; a small copy lies beside its picture. Refuses a malformed key.</summary>
    public static string ToStoredPath(this string key)
    {
        string area = key.StartsWith(RAW_CRAWL_AREA, StringComparison.Ordinal) ? RAW_CRAWL_AREA : string.Empty;
        string name = key[area.Length..];
        string id = name.EndsWith(SMALL_COPY_ENDING, StringComparison.Ordinal) ? name[..^SMALL_COPY_ENDING.Length] : name;
        return Guid.TryParseExact(id, KEY_FORMAT, out _)
            ? $"{area}{name[..FOLDER_NAME_LENGTH]}/{name}"
            : throw new ArgumentException("A storage key is 32 hexadecimal digits, and that of a small copy ends in .small.", nameof(key));
    }
}
