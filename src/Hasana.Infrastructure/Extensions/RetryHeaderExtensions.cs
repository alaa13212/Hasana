using System.Net.Http.Headers;

namespace Hasana.Infrastructure.Extensions;

internal static class RetryHeaderExtensions
{
    /// <summary>The pause a <c>Retry-After</c> header asks for at <paramref name="now" />; null without one.</summary>
    public static TimeSpan? PauseFrom(this RetryConditionHeaderValue? asked, DateTimeOffset now) => asked?.Delta ?? asked?.Date - now;
}
