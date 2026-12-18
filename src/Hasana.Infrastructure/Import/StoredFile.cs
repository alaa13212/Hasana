namespace Hasana.Infrastructure.Import;

/// <summary>A file copied into Hasana's storage: the key it lies under and its size in bytes.</summary>
internal readonly record struct StoredFile(string Key, long Size);
