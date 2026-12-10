namespace Hasana.Domain.People;

/// <summary>The rules for the domain part of an email, such as alnoor.example.</summary>
public static class EmailDomain
{
    public const int MAX_LENGTH = 253;

    /// <summary>The characters that separate the domains in a typed list.</summary>
    private static readonly char[] LIST_SEPARATORS = [',', ';', ' ', '\t', '\r', '\n'];

    /// <summary>The domain of <paramref name="email" />, normalised: everything after its last @.</summary>
    public static string Of(string email)
    {
        string normalised = EmailAddress.Normalise(email);
        return normalised[(normalised.LastIndexOf('@') + 1)..];
    }

    /// <summary>The form a domain is checked, stored and compared in: trimmed, without a leading @, in lower case.</summary>
    public static string Normalise(string domain) => domain.Trim().TrimStart('@').ToLowerInvariant();

    /// <summary>The domains in <paramref name="text" />, separated by commas, semicolons or spaces, normalised and each listed once.</summary>
    public static IReadOnlyList<string> ParseList(string text) =>
        text.Split(LIST_SEPARATORS, StringSplitOptions.RemoveEmptyEntries).Select(Normalise).Where(domain => domain.Length > 0).Distinct().ToList();

    /// <summary>Whether <paramref name="domain" />, normalised, is a host name of at least two labels, such as alnoor.example.</summary>
    public static bool IsValid(string domain)
    {
        string normalised = Normalise(domain);
        return normalised.Length <= MAX_LENGTH && normalised.Contains('.') && Uri.CheckHostName(normalised) == UriHostNameType.Dns;
    }
}
