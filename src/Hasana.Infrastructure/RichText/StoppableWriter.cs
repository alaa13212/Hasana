using System.Globalization;

namespace Hasana.Infrastructure.RichText;

/// <summary>Collects text until <paramref name="cancellationToken" /> is cancelled.</summary>
internal sealed class StoppableWriter(CancellationToken cancellationToken) : StringWriter(CultureInfo.InvariantCulture)
{
    public override void Write(char value)
    {
        cancellationToken.ThrowIfCancellationRequested();
        base.Write(value);
    }

    public override void Write(char[] buffer, int index, int count)
    {
        cancellationToken.ThrowIfCancellationRequested();
        base.Write(buffer, index, count);
    }

    public override void Write(ReadOnlySpan<char> buffer)
    {
        cancellationToken.ThrowIfCancellationRequested();
        base.Write(buffer);
    }

    public override void Write(string? value)
    {
        cancellationToken.ThrowIfCancellationRequested();
        base.Write(value);
    }
}
