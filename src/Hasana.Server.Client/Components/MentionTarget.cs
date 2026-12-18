using Hasana.Domain.Comments;
using Hasana.Domain.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>An item a person can mention, with the name it had when it was listed.</summary>
public sealed record MentionTarget(MentionKind Kind, long Id, string Name)
{
    /// <summary>The Markdown link that mentions the item: its name, or its number and name for a task, around its Hasana address.</summary>
    public string ToMarkdown()
    {
        MentionLink link = new(Kind, Id);
        return $"[{link.TextFor(Name).EscapeMarkdownLinkText()}]({link.ToAddress()})";
    }
}
