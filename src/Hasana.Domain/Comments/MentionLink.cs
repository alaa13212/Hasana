using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Comments;

/// <summary>The item a <c>hasana:</c> address names: its kind and its id.</summary>
public readonly partial record struct MentionLink(MentionKind Kind, long Id)
{
    /// <summary>How many times its stored length a text may be as a person sends it, with the longest names in its mentions.</summary>
    public const int TYPED_LENGTH_FACTOR = 64;

    /// <summary>The size a picture shows in when its address carries none.</summary>
    public const PictureSize DEFAULT_SIZE = PictureSize.Medium;

    private const string SCHEME = "hasana:";
    private const char SEPARATOR = '/';
    private const char QUERY_START = '?';
    private const char QUERY_SEPARATOR = '&';
    private const string SIZE_PARAMETER = "size=";

    private static readonly Dictionary<string, MentionKind> KINDS = Enum.GetValues<MentionKind>().ToDictionary(kind => kind.ToString(), StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, PictureSize> SIZES = Enum.GetValues<PictureSize>().ToDictionary(size => size.ToString(), StringComparer.OrdinalIgnoreCase);

    /// <summary>The kinds of item an address may name, as an address has them.</summary>
    public static IReadOnlyCollection<string> KindNames { get; } = [.. KINDS.Values.Select(AddressNameOf)];

    /// <summary>The sizes a picture's address may carry, as an address has them.</summary>
    public static IReadOnlyCollection<string> SizeNames { get; } = [.. SIZES.Values.Select(AddressNameOf)];

    /// <summary>Reads <c>hasana:kind/id</c>, where an attachment's may end in a query such as <c>?size=small</c>; false for any other address, an unknown kind or an id that is not a positive whole number.</summary>
    public static bool TryParse(string? address, out MentionLink link)
    {
        link = default;
        if (address is null || !address.StartsWith(SCHEME, StringComparison.OrdinalIgnoreCase))
            return false;

        string[] parts = address[SCHEME.Length..].Split(SEPARATOR, 2);
        if (parts.Length != 2 || !KINDS.TryGetValue(parts[0], out MentionKind kind))
            return false;

        string number = kind == MentionKind.Attachment ? parts[1].Split(QUERY_START)[0] : parts[1];
        if (!long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out long id) || id <= 0)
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

    /// <summary>The size the address of a picture carries; null when it carries none of the known sizes.</summary>
    public static PictureSize? SizeIn(string? address)
    {
        if (!TryParse(address, out MentionLink link) || link.Kind != MentionKind.Attachment)
            return null;

        foreach (string part in address!.Split(QUERY_START, 2).Skip(1).SelectMany(query => query.Split(QUERY_SEPARATOR)))
        {
            if (part.StartsWith(SIZE_PARAMETER, StringComparison.OrdinalIgnoreCase) && SIZES.TryGetValue(part[SIZE_PARAMETER.Length..], out PictureSize size))
                return size;
        }

        return null;
    }

    /// <summary>What a picture's address ends in to carry <paramref name="size" />, such as <c>?size=small</c>; empty for none.</summary>
    public static string QueryOf(PictureSize? size) => size is { } known ? $"{QUERY_START}{SIZE_PARAMETER}{AddressNameOf(known)}" : string.Empty;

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

    /// <summary><paramref name="text" /> with the address of each attachment whose id is among <paramref name="replacements" /> naming the one with the id it has there.</summary>
    public static string ReplaceAttachments(string text, IReadOnlyDictionary<long, long> replacements) => AttachmentAddress().Replace(text, address =>
        long.TryParse(address.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && replacements.TryGetValue(id, out long replacement)
            ? new MentionLink(MentionKind.Attachment, replacement).ToAddress()
            : address.Value);

    /// <summary>What the link's brackets hold for an item called <paramref name="name" />: a person's after an @, a task's after its number.</summary>
    public string TextFor(string name) => Kind switch
    {
        MentionKind.Person => $"@{name}",
        MentionKind.Task => $"#{Id.ToInvariantString()} {name}",
        _ => name,
    };

    /// <summary>The address that names the item, such as <c>hasana:task/118</c>.</summary>
    public string ToAddress() => $"{SCHEME}{AddressNameOf(Kind)}{SEPARATOR}{Id.ToInvariantString()}";

    /// <summary>How an address writes <paramref name="value" />.</summary>
    public static string AddressNameOf<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    [GeneratedRegex("hasana:attachment/([0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AttachmentAddress();
}
