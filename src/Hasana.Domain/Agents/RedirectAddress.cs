namespace Hasana.Domain.Agents;

/// <summary>The rules of the addresses a client may have a person sent back to: https, or a program on the person's own computer, reached by http or by a scheme of its own.</summary>
public static class RedirectAddress
{
    public const int MAX_LENGTH = 500;

    private const char FIRST_PRINTABLE = '!';
    private const char LAST_PRINTABLE = '~';
    private const string SCHEME_END = "://";
    private const string PATH_AFTER_SCHEME = ":/";

    /// <summary>The schemes that belong to no single program.</summary>
    private static readonly string[] SHARED_SCHEMES =
    [
        "http", "https", "ws", "wss", "ftp", "ftps", "sftp", "ssh", "telnet", "ldap", "ldaps", "smb", "nfs", "dav", "davs", "webdav", "webdavs", "rtsp", "rdp", "vnc", "irc", "ircs", "git", "svn",
        "gopher", "nntp", "news", "file", "javascript", "vbscript", "data", "blob", "filesystem", "about", "view-source", "intent",
    ];

    /// <summary>Whether <paramref name="address" /> is an https address, an http loopback one or one with a scheme of a program's own, without a fragment, user info or spaces.</summary>
    public static bool IsAllowed(string address) =>
        address.Length <= MAX_LENGTH
        && address.All(character => character is >= FIRST_PRINTABLE and <= LAST_PRINTABLE and not '\\')
        && Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
        && uri.UserInfo.Length == 0
        && !address.Contains('#')
        && (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) || HasOwnScheme(uri));

    /// <summary>Whether <paramref name="address" /> leads to a program on the computer the browser runs on.</summary>
    public static bool IsOnThisComputer(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && (uri.IsLoopback || HasOwnScheme(uri));

    /// <summary>Whether <paramref name="address" /> opens a program by a scheme of the program's own, such as <c>desk://</c>.</summary>
    public static bool OpensByOwnScheme(string address) => Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && HasOwnScheme(uri);

    /// <summary>What names the place <paramref name="address" /> leads to: its host, or its scheme, such as <c>desk://</c>, when that is a program's own; null when it is no address.</summary>
    public static string? PlaceOf(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri))
            return null;

        return HasOwnScheme(uri) ? uri.Scheme + SCHEME_END : uri.IdnHost;
    }

    /// <summary>The <see cref="PlaceOf">place</see> of <paramref name="address" /> when it is a website or a program with a scheme of its own; null for a place that any program may share.</summary>
    public static string? OwnPlaceOf(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) && (HasOwnScheme(uri) || (uri.Scheme == Uri.UriSchemeHttps && !uri.IsLoopback)) ? PlaceOf(address) : null;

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

    /// <summary>Whether the scheme of <paramref name="address" /> is one that a program made its own, with a path after it.</summary>
    private static bool HasOwnScheme(Uri address) =>
        !SHARED_SCHEMES.Contains(address.Scheme) && address.OriginalString.AsSpan(address.Scheme.Length).StartsWith(PATH_AFTER_SCHEME);

    private static string AfterAuthority(string address)
    {
        int authority = address.IndexOf("//", StringComparison.Ordinal) + 2;
        int end = address.IndexOfAny(['/', '?'], authority);
        return end < 0 ? string.Empty : address[end..];
    }
}
