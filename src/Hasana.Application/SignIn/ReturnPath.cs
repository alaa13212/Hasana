namespace Hasana.Application.SignIn;

/// <summary>The path of the page inside Hasana that someone asked for before they had to sign in.</summary>
public static class ReturnPath
{
    /// <summary>The query parameter of a page on the way that holds the path.</summary>
    public const string PARAMETER = "return-to";

    /// <summary>The most characters a path has.</summary>
    public const int MAX_LENGTH = 1000;

    private const string ANY_SITE = "https://hasana.invalid";

    private const string OTHER_SITE_PREFIX = "//";

    /// <summary><paramref name="path" /> with its query and fragment, such as <c>/projects/1?task=1</c>, or null when it leads out of Hasana, is longer than <see cref="MAX_LENGTH" /> or is no path.</summary>
    public static string? Read(string? path)
    {
        if (path is not ['/', ..] || !Uri.TryCreate(ANY_SITE + path, UriKind.Absolute, out Uri? address))
            return null;

        string inside = address.PathAndQuery + address.Fragment;
        return inside.Length > MAX_LENGTH || inside.StartsWith(OTHER_SITE_PREFIX, StringComparison.Ordinal) ? null : inside;
    }
}
