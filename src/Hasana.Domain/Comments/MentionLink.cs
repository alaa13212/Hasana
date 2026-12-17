using System.Globalization;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Comments;

/// <summary>The item a <c>hasana:</c> address names: its kind and its id.</summary>
public readonly record struct MentionLink(MentionKind Kind, long Id)
{
    /// <summary>How many times its stored length a text may be as a person sends it, with the longest names in its mentions.</summary>
    public const int TYPED_LENGTH_FACTOR = 64;

    private const string SCHEME = "hasana:";
    private const char SEPARATOR = '/';

    private static readonly Dictionary<string, MentionKind> KINDS = Enum.GetValues<MentionKind>().ToDictionary(kind => kind.ToString(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads <c>hasana:kind/id</c>; false for any other address, an unknown kind or an id that is not a positive whole number.</summary>
    public static bool TryParse(string? address, out MentionLink link)
    {
        link = default;
        if (address is null || !address.StartsWith(SCHEME, StringComparison.OrdinalIgnoreCase))
            return false;

        string[] parts = address[SCHEME.Length..].Split(SEPARATOR);
        if (parts.Length != 2 || !KINDS.TryGetValue(parts[0], out MentionKind kind))
            return false;

        if (!long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long id) || id <= 0)
            return false;

        link = new MentionLink(kind, id);
        return true;
    }

    /// <summary>
    ///     Reads the kind of a <c>hasana:</c> address, whatever follows it; false for any other address and for an unknown kind. A
    ///     malformed id still names a kind, so a reader never sees what its link text said.
    /// </summary>
    public static bool TryParseKind(string? address, out MentionKind kind)
    {
        kind = default;
        if (address is null || !address.StartsWith(SCHEME, StringComparison.OrdinalIgnoreCase))
            return false;

        string name = address[SCHEME.Length..].Split(SEPARATOR)[0];
        return KINDS.TryGetValue(name, out kind);
    }

    /// <summary>Whether <paramref name="text" /> holds a <c>hasana:</c> address of a known kind anywhere in it.</summary>
    public static bool HoldsAddress(string? text)
    {
        if (text is null)
            return false;

        for (int index = text.IndexOf(SCHEME, StringComparison.OrdinalIgnoreCase); index >= 0; index = text.IndexOf(SCHEME, index + 1, StringComparison.OrdinalIgnoreCase))
        {
            if (TryParseKind(text[index..], out _))
                return true;
        }

        return false;
    }

    /// <summary>What the link's brackets hold for an item called <paramref name="name" />: a person's after an @, a task's after its number.</summary>
    public string TextFor(string name) => Kind switch
    {
        MentionKind.Person => $"@{name}",
        MentionKind.Task => $"#{Id.ToInvariantString()} {name}",
        _ => name,
    };

    /// <summary>The address that names the item, such as <c>hasana:task/118</c>.</summary>
    public string ToAddress() => $"{SCHEME}{Kind.ToString().ToLowerInvariant()}{SEPARATOR}{Id.ToInvariantString()}";
}
