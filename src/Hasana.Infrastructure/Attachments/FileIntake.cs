namespace Hasana.Infrastructure.Attachments;

/// <summary>A file being uploaded: the name it came with, its bytes, how many there are when the sender says and how many there may be.</summary>
internal sealed record FileIntake(string Name, Stream Content, long? Length, long Limit);
