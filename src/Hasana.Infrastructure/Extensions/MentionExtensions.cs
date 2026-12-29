using System.Globalization;
using System.Text.RegularExpressions;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the mentions a text holds.</summary>
internal static partial class MentionExtensions
{
    /// <summary>How the address of a person starts in a text; their id follows.</summary>
    private const string PERSON_ADDRESS = "hasana:person/";

    /// <summary>The mention of a Hasana link that names a person, task, team, project or portfolio.</summary>
    public static Mention ToMention(this MentionLink link) => new() { Kind = link.Kind, TargetId = link.Id };

    /// <summary>The Mention of <paramref name="link" />, as it is stored.</summary>
    public static string ToMarkdown(this MentionLink link) => $"[]({link.ToAddress()})";

    /// <summary>The ids of what the mentions of <paramref name="kind" /> name, each once, in the order first named.</summary>
    public static long[] IdsOf(this IEnumerable<MentionLink> mentions, MentionKind kind) => mentions.Where(mention => mention.Kind == kind).Select(mention => mention.Id).Distinct().ToArray();

    /// <summary>The ids of the people whose addresses stand anywhere in <paramref name="text" />.</summary>
    public static IEnumerable<long> MentionedPersonIds(this string text) => text.Contains(PERSON_ADDRESS, StringComparison.OrdinalIgnoreCase)
        ? PersonAddress().Matches(text).Select(match => long.TryParse(match.Groups["id"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : 0).Where(id => id > 0)
        : [];

    [GeneratedRegex(PERSON_ADDRESS + "(?<id>[0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PersonAddress();
}
