namespace Hasana.Infrastructure.Extensions;

internal static class StorageKeyExtensions
{
    private const int FOLDER_NAME_LENGTH = 2;

    /// <summary>Where the file under <paramref name="key" /> lies in a storage: a folder named by its first two characters, then the key.</summary>
    public static string ToStoredPath(this string key) => $"{key[..FOLDER_NAME_LENGTH]}/{key}";
}
