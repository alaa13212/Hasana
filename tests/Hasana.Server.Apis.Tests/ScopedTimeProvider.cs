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
        if (context is not null &&
            context.Request.Headers.TryGetValue(HEADER, out StringValues values) &&
            long.TryParse(values.ToString(), CultureInfo.InvariantCulture, out long ticks))
            return new DateTimeOffset(ticks, TimeSpan.Zero);

        return fallback().GetUtcNow();
    }

    public override long GetTimestamp() => fallback().GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
        fallback().CreateTimer(callback, state, dueTime, period);
}
