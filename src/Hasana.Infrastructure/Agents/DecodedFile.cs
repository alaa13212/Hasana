namespace Hasana.Infrastructure.Agents;

/// <summary>A file an agent sent, decoded.</summary>
internal sealed record DecodedFile(string Name, byte[] Content)
{
    /// <summary>The attachment id that stands for a file not stored yet.</summary>
    public const long NOT_STORED_ID = 0;
}
