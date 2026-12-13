namespace Hasana.Domain.Agents;

/// <summary>The rules of the addresses a client may have a person sent back to: https, or a program on the person's own computer.</summary>
public static class RedirectAddress
{
    public const int MAX_LENGTH = 500;

    private const char FIRST_PRINTABLE = '!';
    private const char LAST_PRINTABLE = '~';

    /// <summary>Whether <paramref name="address" /> is an https address or an http loopback one, without a fragment, user info or spaces.</summary>
    public static bool IsAllowed(string address) =>
        address.Length <= MAX_LENGTH
        && address.All(character => character is >= FIRST_PRINTABLE and <= LAST_PRINTABLE and not '\\')
        && Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
        && uri.UserInfo.Length == 0
        && !address.Contains('#')
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback));

    /// <summary>Whether <paramref name="address" /> leads to a program on the computer the browser runs on.</summary>
    public static bool IsLoopback(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.IsLoopback;

    /// <summary>The host of <paramref name="address" />; null when it is no address.</summary>
    public static string? HostOf(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) ? uri.IdnHost : null;

    /// <summary>The host of <paramref name="address" /> when it is an https address on the network; null otherwise.</summary>
    public static string? WebsiteOf(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps && !uri.IsLoopback ? uri.IdnHost : null;

    /// <summary>
    ///     Whether <paramref name="requested" /> is the <paramref name="registered" /> address character for character, the
    ///     port aside for an http loopback one.
    /// </summary>
    public static bool Matches(string registered, string requested)
    {
        if (string.Equals(registered, requested, StringComparison.Ordinal))
            return true;
        if (!IsAllowed(registered) || !IsAllowed(requested))
            return false;

        Uri expected = new(registered);
        Uri actual = new(requested);
        return expected.Scheme == Uri.UriSchemeHttp && actual.Scheme == Uri.UriSchemeHttp
                                                    && string.Equals(expected.Host, actual.Host, StringComparison.Ordinal)
                                                    && string.Equals(AfterAuthority(registered), AfterAuthority(requested), StringComparison.Ordinal);
    }

    private static string AfterAuthority(string address)
    {
        int authority = address.IndexOf("//", StringComparison.Ordinal) + 2;
        int end = address.IndexOfAny(['/', '?'], authority);
        return end < 0 ? string.Empty : address[end..];
    }
}
