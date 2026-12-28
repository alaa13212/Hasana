using System.Net;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the status of an outside server's answer.</summary>
internal static class HttpStatusCodeExtensions
{
    /// <summary>Whether <paramref name="status" /> is one of the 3xx, which send the caller elsewhere.</summary>
    public static bool IsRedirect(this HttpStatusCode status) => (int)status is >= 300 and < 400;
}
