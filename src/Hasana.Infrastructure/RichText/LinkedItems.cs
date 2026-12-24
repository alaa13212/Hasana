using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Markdig.Syntax;

namespace Hasana.Infrastructure.RichText;

/// <summary>What documents link to: the items they mention and the ids of the attachments they link to or show, each once.</summary>
internal sealed record LinkedItems(IReadOnlyList<MentionLink> Mentions, long[] AttachmentIds)
{
    public int Count => Mentions.Count + AttachmentIds.Length;

    public static LinkedItems Of(params MarkdownDocument[] documents) => new(documents.SelectMany(document => document.Mentions()).Distinct().ToList(),
        documents.SelectMany(document => document.AttachmentIds()).Distinct().ToArray());

    /// <summary>The ids of the mentioned items of <paramref name="kind" />.</summary>
    public long[] IdsOf(MentionKind kind) => Mentions.Where(mention => mention.Kind == kind).Select(mention => mention.Id).ToArray();
}
