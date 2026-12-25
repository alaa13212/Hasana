using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>A test clock that reads the caller's time from the request header when present, else from the server's clock.</summary>
internal sealed class ScopedTimeProvider(IHttpContextAccessor accessor, Func<FakeTimeProvider> fallback) : TimeProvider
{
    public const string HEADER = "X-Hasana-Test-Clock";

    public override TimeZoneInfo LocalTimeZone => fallback().LocalTimeZone;

    public override long TimestampFrequency => fallback().TimestampFrequency;

    public override DateTimeOffset GetUtcNow()
    {
        HttpContext? context = accessor.HttpContext;
        return context is not null && context.Request.Headers.TryGetValue(HEADER, out StringValues values)
            ? Parse(values.ToString())
            : fallback().GetUtcNow();
    }

    public override long GetTimestamp() => fallback().GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        fallback().CreateTimer(callback, state, dueTime, period);

    /// <summary>The time a <see cref="HEADER" /> of <paramref name="ticks" /> names.</summary>
    public static DateTimeOffset Parse(string ticks) => new(long.Parse(ticks, CultureInfo.InvariantCulture), TimeSpan.Zero);
}
