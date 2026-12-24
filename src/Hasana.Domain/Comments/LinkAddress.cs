namespace Hasana.Domain.Comments;

/// <summary>The addresses a link in Rich text opens.</summary>
public static class LinkAddress
{
    private const char SCHEME_END = ':';

    /// <summary>The schemes of the addresses a link opens.</summary>
    public static IReadOnlyCollection<string> Schemes { get; } = ["https", "http", "mailto"];

    /// <summary>Whether <paramref name="address" /> starts with one of <see cref="Schemes" />, in any case.</summary>
    public static bool HasOpenedScheme(string? address)
    {
        int end = address?.IndexOf(SCHEME_END) ?? -1;
        return end > 0 && Schemes.Contains(address![..end], StringComparer.OrdinalIgnoreCase);
    }
}
