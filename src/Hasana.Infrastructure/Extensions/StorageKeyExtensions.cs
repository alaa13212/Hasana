namespace Hasana.Infrastructure.Extensions;

internal static class StorageKeyExtensions
{
    private const int FOLDER_NAME_LENGTH = 2;
    private const string KEY_FORMAT = "N";

    /// <summary>A new key to keep a file under: 32 hexadecimal digits.</summary>
    public static string NewStorageKey() => Guid.NewGuid().ToString(KEY_FORMAT);

    /// <summary>Where the file under <paramref name="key" /> lies in a storage: a folder named by its first two characters, then the key; refuses a malformed key.</summary>
    public static string ToStoredPath(this string key) => Guid.TryParseExact(key, KEY_FORMAT, out _)
        ? $"{key[..FOLDER_NAME_LENGTH]}/{key}"
        : throw new ArgumentException("A storage key is 32 hexadecimal digits.", nameof(key));
}
