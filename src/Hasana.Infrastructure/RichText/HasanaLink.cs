using System.Globalization;

namespace Hasana.Infrastructure.RichText;

/// <summary>The item a <c>hasana:</c> address names: its kind and its id.</summary>
internal readonly record struct HasanaLink(HasanaLinkKind Kind, long Id)
{
    private const string SCHEME = "hasana:";
    private const char SEPARATOR = '/';

    private static readonly Dictionary<string, HasanaLinkKind> KINDS = new(StringComparer.OrdinalIgnoreCase)
    {
        ["person"] = HasanaLinkKind.Person,
        ["task"] = HasanaLinkKind.Task,
        ["project"] = HasanaLinkKind.Project,
        ["team"] = HasanaLinkKind.Team,
        ["portfolio"] = HasanaLinkKind.Portfolio,
        ["attachment"] = HasanaLinkKind.Attachment,
    };

    /// <summary>Reads <c>hasana:kind/id</c>; false for any other address, an unknown kind or an id that is not a positive whole number.</summary>
    public static bool TryParse(string? address, out HasanaLink link)
    {
        link = default;
        if (address is null || !address.StartsWith(SCHEME, StringComparison.OrdinalIgnoreCase))
            return false;

        string[] parts = address[SCHEME.Length..].Split(SEPARATOR);
        if (parts.Length != 2 || !KINDS.TryGetValue(parts[0], out HasanaLinkKind kind))
            return false;

        if (!long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long id) || id <= 0)
            return false;

        link = new HasanaLink(kind, id);
        return true;
    }
}
