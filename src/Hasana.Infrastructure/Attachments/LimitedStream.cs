using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Attachments;

/// <summary>
///     Reads another stream, counting, and refuses with <see cref="Refusal.AttachmentTooLarge" /> once it gives more than <paramref name="limit" /> bytes; keeps up to
///     <paramref name="keptLength" /> of them for <see cref="Whole" />.
/// </summary>
internal sealed class LimitedStream(Stream inner, long limit, int keptLength = 0) : Stream
{
    private readonly MemoryStream _kept = new();

    /// <summary>How many bytes were read.</summary>
    public long Count { get; private set; }

    /// <summary>Whether it gave more than the limit.</summary>
    public bool IsOverLimit => Count > limit;

    /// <summary>Every byte read, when they are few enough to be kept; else null.</summary>
    public byte[]? Whole => Count > 0 && Count <= keptLength ? _kept.ToArray() : null;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => Count;
        set => throw new NotSupportedException();
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        int read = await inner.ReadAsync(buffer, cancellationToken);
        return Counted(buffer.Span[..read]);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => Counted(buffer.AsSpan(offset, inner.Read(buffer, offset, count)));

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    private int Counted(ReadOnlySpan<byte> read)
    {
        Count += read.Length;
        if (Count <= keptLength)
            _kept.Write(read);

        return IsOverLimit ? throw new RefusedException(Refusal.AttachmentTooLarge) : read.Length;
    }
}
