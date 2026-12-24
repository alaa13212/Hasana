namespace Hasana.Domain.Extensions;

public static class DateTimeOffsetExtensions
{
    /// <summary>The later of <paramref name="moment" /> and <paramref name="other" />.</summary>
    public static DateTimeOffset OrLater(this DateTimeOffset moment, DateTimeOffset other) => moment > other ? moment : other;
}
