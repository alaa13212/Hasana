using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax.Inlines;

namespace Hasana.Infrastructure.RichText;

/// <summary>The mentioned items one reader may read, and the words for a private item of each kind in their language.</summary>
internal sealed record ReaderMentions(IReadOnlyDictionary<MentionLink, LinkedItem> Items, Func<MentionKind, string> PrivateWordsOf)
{
    /// <summary>
    ///     What the brackets of <paramref name="link" /> hold for the reader: the item's current name, as
    ///     <see cref="MentionLink.TextFor" /> writes a person's, or the private words of its kind.
    /// </summary>
    public string TextOf(MentionKind kind, LinkInline link)
    {
        LinkedItem item = link.ItemOf(kind, Items);
        if (item.PrivateKind is not null || !MentionLink.TryParse(link.Url, out MentionLink target))
            return PrivateWordsOf(kind);

        return kind == MentionKind.Person ? target.TextFor(item.Text) : item.Text;
    }

    /// <summary>As <see cref="TextOf" />, written to stand between the brackets of a link in Markdown.</summary>
    public string EditedTextOf(MentionKind kind, LinkInline link) => TextOf(kind, link).EscapeMarkdownLinkText();
}
