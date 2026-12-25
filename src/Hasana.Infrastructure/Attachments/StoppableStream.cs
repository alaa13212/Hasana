namespace Hasana.Infrastructure.Attachments;

/// <summary>Reads <paramref name="content" />, which seems to end once <paramref name="stop" /> is cancelled.</summary>
internal sealed class StoppableStream(byte[] content, CancellationToken stop) : MemoryStream(content, false)
{
    public override int Read(byte[] buffer, int offset, int count) => stop.IsCancellationRequested ? 0 : base.Read(buffer, offset, count);

    public override int Read(Span<byte> buffer) => stop.IsCancellationRequested ? 0 : base.Read(buffer);
}
