using Microsoft.Extensions.Time.Testing;
using Microsoft.Net.Http.Headers;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Moves the end of each cookie the server sets from the test's clock to the system clock, the only one a <see cref="System.Net.CookieContainer" /> reads.
/// </summary>
internal sealed class CookieClockHandler(Func<FakeTimeProvider> fallback) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await base.SendAsync(request, cancellationToken);
        if (!response.Headers.TryGetValues(HeaderNames.SetCookie, out IEnumerable<string>? values))
            return response;

        TimeSpan behind = TimeProvider.System.GetUtcNow() - TimeOf(request);
        string[] moved = [.. values.Select(value => Move(value, behind))];
        response.Headers.Remove(HeaderNames.SetCookie);
        response.Headers.Add(HeaderNames.SetCookie, moved);
        return response;
    }

    /// <summary>The time the server answered <paramref name="request" /> at, read as <see cref="ScopedTimeProvider" /> reads it.</summary>
    private DateTimeOffset TimeOf(HttpRequestMessage request) =>
        request.Headers.TryGetValues(ScopedTimeProvider.HEADER, out IEnumerable<string>? values)
            ? ScopedTimeProvider.Parse(values.Single())
            : (CallingTest.Of(request)?.World.Clock ?? fallback()).GetUtcNow();

    private static string Move(string value, TimeSpan by)
    {
        SetCookieHeaderValue cookie = SetCookieHeaderValue.Parse(value);
        cookie.Expires += by;
        return cookie.ToString();
    }
}
