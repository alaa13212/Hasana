using System.Net;
using System.Text.RegularExpressions;
using Hasana.Domain.Comments;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The words that stand for the items in rich text that its reader may not read.</summary>
public static partial class PrivateMentionText
{
    /// <summary><paramref name="html" />, as the server rendered it, with each private mention, which names only its kind, holding the words for that.</summary>
    public static string WithPrivateWords(this string html, IStringLocalizer<Strings> localizer) => PrivateMention().Replace(html, mention =>
        Enum.TryParse(mention.Groups["kind"].Value, true, out MentionKind kind)
            ? $"<span class=\"mention mention-private\" data-kind=\"{mention.Groups["kind"].Value}\" dir=\"auto\">{WebUtility.HtmlEncode(localizer[$"Private{kind}"])}</span>"
            : mention.Value);

    [GeneratedRegex("<span class=\"mention mention-private\" data-kind=\"(?<kind>[a-z]+)\"></span>")]
    private static partial Regex PrivateMention();
}
