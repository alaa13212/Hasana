using Hasana.Domain.Comments;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Components;

/// <summary>An item a person can mention, with the name it had when it was listed.</summary>
public sealed record MentionTarget(MentionKind Kind, long Id, string Name)
{
    /// <summary>The Markdown link that mentions the item: its name, or its number and name for a task, around its Hasana address.</summary>
    public string ToMarkdown()
    {
        string text = Kind switch
        {
            MentionKind.Person => $"@{Name}",
            MentionKind.Task => $"#{Id} {Name}",
            _ => Name,
        };
        return $"[{text.EscapeMarkdownLinkText()}](hasana:{Kind.ToString().ToLowerInvariant()}/{Id})";
    }
}
