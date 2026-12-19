using Hasana.Domain.Attachments;

namespace Hasana.Infrastructure.Import;

/// <summary>A file copied into Hasana's storage: the key it lies under, its size in bytes and where its malware scan stands.</summary>
internal readonly record struct StoredFile(string Key, long Size, ScanState Scan);
