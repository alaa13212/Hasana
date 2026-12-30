namespace Hasana.RemoteService;

/// <summary>Gives out <paramref name="content" /> with a pause after every <see cref="PIECE_BYTES" />.</summary>
internal sealed class PausingStream(ArraySegment<byte> content) : MemoryStream(content.Array!, content.Offset, content.Count, false)
{
    /// <summary>How many bytes are given out between two pauses.</summary>
    public const int PIECE_BYTES = 64 * 1024;

    private int _sincePause;

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (_sincePause >= PIECE_BYTES)
        {
            await Task.Yield();
            _sincePause = 0;
        }

        cancellationToken.ThrowIfCancellationRequested();

        int count = Read(buffer.Span);
        _sincePause += count;
        return count;
    }
}
