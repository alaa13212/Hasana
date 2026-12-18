namespace Hasana.Domain.Extensions;

/// <summary>Helpers for web addresses written as text.</summary>
public static class WebAddressExtensions
{
    /// <summary>Whether <paramref name="text" />, trimmed, is a whole http or https address.</summary>
    public static bool IsWebAddress(this string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps);
}
