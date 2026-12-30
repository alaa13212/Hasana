using System.Net;
using System.Text.RegularExpressions;
using Hasana.Application.Comments;
using Hasana.Application.Mentions;
using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>What answering a comment starts from.</summary>
public static partial class CommentQuotes
{
    /// <summary>The most letters of a comment that are quoted.</summary>
    private const int MAX_LENGTH = 240;

    /// <summary>The first of the private use characters, each of which holds the place of a mention while the words around it are escaped.</summary>
    private const char FIRST_PLACE = '\uE000';

    /// <summary>
    ///     The Markdown that quotes the start of <paramref name="comment" /> on one line and mentions its author, when that is a person, with room to write after it. What
    ///     the comment quotes itself stays out, and work it mentions stays a Mention, which keeps its name from who may not read it; work private to the one who quotes reads as the words they see for it.
    /// </summary>
    public static string QuoteOf(this NavigationManager navigation, CommentView comment, IStringLocalizer<Strings> localizer)
    {
        List<string> mentions = new();
        string marked = Mention().Replace(Quoted().Replace(comment.BodyHtml.WithPrivateWords(localizer), " "), found =>
        {
            string address = navigation.ToAbsoluteUri(WebUtility.HtmlDecode(found.Groups["address"].Value)).AbsoluteUri;
            if (navigation.ItemAt(address) is not { } link)
                return found.Groups["words"].Value;

            mentions.Add($"[{WebUtility.HtmlDecode(found.Groups["words"].Value).EscapeMarkdownLinkText()}]({link.ToAddress()})");
            return ((char)(FIRST_PLACE + mentions.Count - 1)).ToString();
        });
        string plain = Space().Replace(WebUtility.HtmlDecode(Tag().Replace(BlockEnd().Replace(marked, " "), string.Empty)), " ").Trim();
        string words = plain.CutTo(MAX_LENGTH).ToMarkdownLine();
        for (int index = 0; index < mentions.Count; index++)
            words = words.Replace(((char)(FIRST_PLACE + index)).ToString(), mentions[index], StringComparison.Ordinal);

        string author = comment.Author is { Id: { } id, IsNamed: true, Kind: ActorKind.Person or ActorKind.Agent } person
            ? $"{MentionSuggestion.Of(new MentionLink(MentionKind.Person, id), person.Name).Markdown}\u00A0"
            : string.Empty;
        return (words.Length == 0 ? string.Empty : $"> {words}").FollowedBy(author);
    }

    /// <summary>A quote inside the comment.</summary>
    [GeneratedRegex("<blockquote.*?</blockquote>", RegexOptions.Singleline)]
    private static partial Regex Quoted();

    /// <summary>A mention that leads to a page.</summary>
    [GeneratedRegex("<a href=\"(?<address>[^\"]*)\" class=\"mention\"[^>]*>(?<words>[^<]*)</a>")]
    private static partial Regex Mention();

    /// <summary>What ends a line or a cell.</summary>
    [GeneratedRegex("</(?:p|li|h[1-6]|pre|td|th|div)>|<[bh]r[^>]*>")]
    private static partial Regex BlockEnd();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Space();
}
