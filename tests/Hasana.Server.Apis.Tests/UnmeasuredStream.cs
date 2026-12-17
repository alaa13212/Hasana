namespace Hasana.Server.Apis.Tests;

/// <summary>Content whose length cannot be told before it is read.</summary>
internal sealed class UnmeasuredStream(byte[] content) : MemoryStream(content)
{
    public override bool CanSeek => false;
}
